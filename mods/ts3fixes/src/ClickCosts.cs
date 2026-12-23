using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Orders that fail beside a good object, and boxes with nothing to decide (docs/12228). Four switches, all ON by default.
    // No tuning value changes, no new texts. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   nearstation      [114400-114402] experiments, samples and gems from the bag go to the nearest free station that works
    //   phonerefusenote  [114403-114405] a refused call or invitation is a corner notice, not a box that stops the game
    //   freegamenote     [114406-114408] the same for the free entry of a sports player's family
    //   swipetell        [114409-114411] a swipe that stops at the door because somebody is in the room says so
    public static partial class Fixes
    {
        const int kClkStation = 114400, kClkPhone = 114403, kClkGame = 114406, kClkSwipe = 114409;
        const string kClkGameKey = "Gameplay/Objects/RabbitHoles/Stadium/AttendGame:FreeGameTitle";
        const BindingFlags kClkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ClkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ClkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ClkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ClkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sClkClone = typeof(ScientificSample.CloneFromSample).GetField("mResearchStation", kClkAll), sClkResearch = typeof(ScientificSample.ResearchSample).GetField("mResearchStation", kClkAll);

        static readonly FieldInfo sClkLoot = typeof(TraitFunctions.SwipeSomething).GetField("mObjectToSteal", kClkAll), sClkGoal = typeof(TraitFunctions.SwipeSomething).GetField("Destination", kClkAll);

        static void ApplyClickCosts()
        {
            if (ShortcutOn("swipetell") && ClkHave("swipetell", sClkLoot, "SwipeSomething.mObjectToSteal") && ClkHave("swipetell", sClkGoal, "SwipeSomething.Destination"))
                Patch(typeof(TraitFunctions.SwipeSomething), "Run", Type.EmptyTypes, typeof(ClkSwipeHook), "RunHook", "RunOrig");
            if (ShortcutOn("nearstation"))
            {
                // ScienceExperiment<T>.RunFromInventory is generic and cannot be swapped. The last test before the start is not.
                Type valid = typeof(GreyedOutTooltipCallback).MakeByRefType();
                Type herb = typeof(Herb.HerbalMedicineExperiment).GetNestedType("Definition", kClkAll), insect = typeof(Terrarium.RadiationExperiment).GetNestedType("Definition", kClkAll),
                    plant = typeof(HorticultureExperiment).GetNestedType("Definition", kClkAll), seed = typeof(GeneSplicingExperiment).GetNestedType("Definition", kClkAll);
                if (ClkHave("nearstation", herb, "HerbalMedicineExperiment+Definition")) Patch(herb, "IsTargetValid", new Type[] { typeof(Sim), typeof(Herb), valid }, typeof(ClkHerbHook), "ValidHook", "ValidOrig");
                if (ClkHave("nearstation", insect, "RadiationExperiment+Definition")) Patch(insect, "IsTargetValid", new Type[] { typeof(Sim), typeof(Terrarium), valid }, typeof(ClkInsectHook), "ValidHook", "ValidOrig");
                if (ClkHave("nearstation", plant, "HorticultureExperiment+Definition")) Patch(plant, "IsTargetValid", new Type[] { typeof(Sim), typeof(Ingredient), valid }, typeof(ClkPlantHook), "ValidHook", "ValidOrig");
                if (ClkHave("nearstation", seed, "GeneSplicingExperiment+Definition")) Patch(seed, "IsTargetValid", new Type[] { typeof(Sim), typeof(GameObject), valid }, typeof(ClkSeedHook), "ValidHook", "ValidOrig");
                if (ClkHave("nearstation", sClkClone, "CloneFromSample.mResearchStation"))
                    Patch(typeof(ScientificSample.CloneFromSample), "RunFromInventory", Type.EmptyTypes, typeof(ClkCloneHook), "RunHook", "RunOrig");
                if (ClkHave("nearstation", sClkResearch, "ResearchSample.mResearchStation"))
                    Patch(typeof(ScientificSample.ResearchSample), "RunFromInventory", Type.EmptyTypes, typeof(ClkResearchHook), "RunHook", "RunOrig");
                Patch(typeof(Gem.CutWithMachine), "RunFromInventory", Type.EmptyTypes, typeof(ClkGemHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("phonerefusenote"))
            {
                Patch(typeof(Phone.Call), "DetermineSimAvailabilityAndShowFailDialogIfNecessary", typeof(ClkAvailHook), "AvailHook", "AvailOrig");
                Patch(typeof(Phone.Call), "DetermineCallOutcome", new Type[] { typeof(string), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(IMiniSimDescription), typeof(bool) }, typeof(ClkOutcomeHook), "OutHook", "OutOrig");
                Patch(typeof(Phone.Call), "DetermineOutcomeForInvitation", typeof(ClkInviteHook), "InvHook", "InvOrig");
                Patch(typeof(Phone.Call), "DetermineOutcomeForMultipleSims", typeof(ClkManyHook), "ManyHook", "ManyOrig");
                Patch(typeof(Phone.Call), "DetermineOutcomeForInviteOver", typeof(ClkOverHook), "OverHook", "OverOrig");
                Type over = typeof(Phone).GetNestedType("CallInviteOver", kClkAll), woo = typeof(Phone).GetNestedType("SendWooHootyText", kClkAll);
                if (ClkHave("phonerefusenote", over, "Phone.CallInviteOver")) Patch(over, "ShowInviteFailedDialog", new Type[] { typeof(string) }, typeof(ClkFailHook), "FailHook", "FailOrig");
                if (ClkHave("phonerefusenote", woo, "Phone.SendWooHootyText")) Patch(woo, "ShowInviteFailedDialog", new Type[] { typeof(string), typeof(Sim) }, typeof(ClkTextHook), "FailHook", "FailOrig");
            }
            if (ShortcutOn("freegamenote"))
                Patch(typeof(Stadium.AttendGame), "InRabbitholePreLoop", Type.EmptyTypes, typeof(ClkGameHook), "PreHook", "PreOrig");
            if (ShortcutOn("phonerefusenote") || ShortcutOn("freegamenote"))
                Patch(typeof(SimpleMessageDialog), "Show", new Type[] { typeof(string), typeof(string), typeof(string), typeof(ModalDialog.PauseMode), typeof(Vector2), typeof(string), typeof(string) }, typeof(ClkShowHook), "ShowHook", "ShowOrig");
        }

        // ---- pure rule (also used by the check) ----------------------------------------------------------------------------

        // Is this box one of the refusals? texts == null: every box of that title is one.
        internal static bool ClkIsRefusal(string title, string text, string wantTitle, string[] texts)
        {
            return title == wantTitle && !string.IsNullOrEmpty(text) && (texts == null || Array.IndexOf(texts, text) >= 0);
        }

        // ---- nearstation -----------------------------------------------------------------------------------------------------

        // The nearest one, chosen with EA's own search (same room first, other floors count as further away), that is free, works and
        // can be walked to. null: none, and EA's choice stands.
        static T ClkNearest<T>(Sim a, T[] all) where T : class, IGameObject
        {
            List<T> skip = new List<T>();
            while (skip.Count < all.Length)
            {
                T t = GlobalFunctions.GetClosestObject<T>(all, a, true, true, false, a.RoomId, skip, ClkWorks);
                if (t == null) return null;
                Route r = a.CreateRoute();
                if (r.PlanToSlot(t, Slot.RoutingSlot_0).Succeeded()) return t;
                skip.Add(t);
            }
            return null;
        }

        static bool ClkWorks(IGameObject o, ref float score)
        {
            return ClkSound(o as GameObject);
        }

        static bool ClkSound(GameObject g) { return g != null && (g.Repairable == null || !g.Repairable.Broken); }

        // The station to use instead of EA's first one, or null.
        static T ClkChoose<T>(Sim a) where T : class, IGameObject
        {
            if (a == null || a.LotCurrent == null) return null;
            T[] all = Sims3.Gameplay.Queries.GetObjects<T>(a.LotCurrent);
            if (all.Length < 2) return null;
            T t = ClkNearest<T>(a, all);
            // None is free and EA's first one is broken: a busy one that works. Without a route test, the Sim who uses it may stand in the way.
            if (t == null && !ClkSound(all[0] as GameObject))
                foreach (T b in all)
                {
                    GameObject g = b as GameObject;
                    if (ClkSound(g) && g.InUse) { t = b; break; }
                }
            return t == null || (object)t == (object)all[0] || !ClkTry("nearstation", kClkStation) ? null : t;
        }

        static InteractionInstance sClkMine;  // the waiting order whose station was chosen here: chosen again at its next test

        // Called while EA tests an experiment. Only the order at the head of the queue that has not begun gets a station; one that was
        // given at a station has it already.
        static void ClkExperiment<T>(Sim a, T target) where T : GameObject
        {
            try
            {
                if (a == null || a.InteractionQueue == null) return;
                GameObject.ScienceExperiment<T> i = a.InteractionQueue.GetHeadInteraction() as GameObject.ScienceExperiment<T>;
                if (i == null || (object)i.Target != (object)target || a.InteractionQueue.RunningInteraction == i) return;
                if (i.ResearchStation != null && sClkMine != i) return;
                i.ResearchStation = null;
                sClkMine = null;
                IResearchStation s = ClkChoose<IResearchStation>(a);
                if (s == null) return;
                i.ResearchStation = s;
                sClkMine = i;
                ClkDone(i.ResearchStation == s, kClkStation);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClkStation + 2]++; }
        }

        public class ClkHerbHook
        {
            public bool ValidHook(Sim a, Herb target, ref GreyedOutTooltipCallback why)
            {
                bool ok = ValidOrig(a, target, ref why);
                if (ok) ClkExperiment<Herb>(a, target);
                return ok;
            }
            public bool ValidOrig(Sim a, Herb target, ref GreyedOutTooltipCallback why) { return false; }
        }

        public class ClkInsectHook
        {
            public bool ValidHook(Sim a, Terrarium target, ref GreyedOutTooltipCallback why)
            {
                bool ok = ValidOrig(a, target, ref why);
                if (ok) ClkExperiment<Terrarium>(a, target);
                return ok;
            }
            public bool ValidOrig(Sim a, Terrarium target, ref GreyedOutTooltipCallback why) { return false; }
        }

        public class ClkPlantHook
        {
            public bool ValidHook(Sim a, Ingredient target, ref GreyedOutTooltipCallback why)
            {
                bool ok = ValidOrig(a, target, ref why);
                if (ok) ClkExperiment<Ingredient>(a, target);
                return ok;
            }
            public bool ValidOrig(Sim a, Ingredient target, ref GreyedOutTooltipCallback why) { return false; }
        }

        public class ClkSeedHook
        {
            public bool ValidHook(Sim a, GameObject target, ref GreyedOutTooltipCallback why)
            {
                bool ok = ValidOrig(a, target, ref why);
                if (ok) ClkExperiment<GameObject>(a, target);
                return ok;
            }
            public bool ValidOrig(Sim a, GameObject target, ref GreyedOutTooltipCallback why) { return false; }
        }

        static void ClkSample(InteractionInstance i, FieldInfo field)
        {
            try
            {
                if (field.GetValue(i) != null) return;
                IResearchStation s = ClkChoose<IResearchStation>(i.InstanceActor as Sim);
                if (s == null) return;
                field.SetValue(i, s);
                ClkDone(field.GetValue(i) == s, kClkStation);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClkStation + 2]++; }
        }

        public class ClkCloneHook
        {
            public bool RunHook()
            {
                ClkSample((InteractionInstance)(object)this, sClkClone);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class ClkResearchHook
        {
            public bool RunHook()
            {
                ClkSample((InteractionInstance)(object)this, sClkResearch);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class ClkGemHook
        {
            public bool RunHook()
            {
                try
                {
                    Gem.CutWithMachine i = (Gem.CutWithMachine)(object)this;
                    GemCuttingMachine m = i.mCuttingMachineToUse == null ? ClkChoose<GemCuttingMachine>(i.InstanceActor as Sim) : null;
                    if (m != null)
                    {
                        i.mCuttingMachineToUse = m;
                        ClkDone(i.mCuttingMachineToUse == m, kClkStation);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kClkStation + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- phonerefusenote, freegamenote -------------------------------------------------------------------------------------

        // What the method of EA that runs now may say in a notice.
        class ClkTalk
        {
            public string Sw, Title;
            public string[] Texts;  // null: every text under this title
            public int Would;
            public Sim Who;         // the Sim of the player
            public ObjectGuid Pic;  // whose picture the notice shows
            public StyledNotification.NotificationStyle Style;
        }
        static ClkTalk sClkTalk;
        public static bool ClkTestRun;            // set by the forced repro, which runs with EA's boxes turned off
        public static StyledNotification ClkNote;  // the last notice shown here (read by the repro)

        static ClkTalk ClkRefusal(object call, string prefix, SimDescription other, params string[] names)
        {
            try
            {
                Phone.Call c = (Phone.Call)call;
                ClkTalk t = new ClkTalk();
                t.Sw = "phonerefusenote";
                t.Would = kClkPhone;
                t.Title = c.GetInteractionName();
                t.Who = c.InstanceActor as Sim;
                t.Pic = other != null && other.CreatedSim != null ? other.CreatedSim.ObjectId : ObjectGuid.InvalidObjectGuid;
                t.Style = StyledNotification.NotificationStyle.kGameMessageNegative;
                if (prefix != null)
                {
                    string key = "Gameplay/Objects/Electronics/Phone/Call" + prefix + ":";
                    bool her = other != null && other.IsFemale;
                    t.Texts = new string[names.Length * 2];
                    for (int n = 0; n < names.Length; n++)
                    {
                        t.Texts[2 * n] = Localization.LocalizeString(key + names[n], new object[0]);
                        t.Texts[2 * n + 1] = other == null ? null : Localization.LocalizeString(her, key + names[n], new object[] { other });
                    }
                }
                return t;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClkPhone + 2]++; }
            return null;
        }

        static ClkTalk ClkFailed(string title, Sim pic)
        {
            ClkTalk t = new ClkTalk();
            t.Sw = "phonerefusenote";
            t.Would = kClkPhone;
            t.Title = title;
            t.Who = Sim.ActiveActor;
            t.Pic = pic == null ? ObjectGuid.InvalidObjectGuid : pic.ObjectId;
            t.Style = StyledNotification.NotificationStyle.kGameMessageNegative;
            return t;
        }

        public class ClkShowHook
        {
            public static void ShowHook(string title, string text, string layout, ModalDialog.PauseMode pause, Vector2 position, string open, string close)
            {
                ClkTalk t = sClkTalk;
                if (t != null)
                    try
                    {
                        if (ClkIsRefusal(title, text, t.Title, t.Texts) && t.Who != null && t.Who.IsSelectable && (ModalDialog.EnableModalDialogs || ClkTestRun) && ClkTry(t.Sw, t.Would))
                        {
                            ClkNote = t.Who.ShowTNSIfSelectable(text, t.Style, t.Pic);
                            ClkDone(ClkNote != null, t.Would);
                            if (ClkNote != null) return;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[t.Would + 2]++; }
                ShowOrig(title, text, layout, pause, position, open, close);
            }
            public static void ShowOrig(string title, string text, string layout, ModalDialog.PauseMode pause, Vector2 position, string open, string close) { }
        }

        public class ClkAvailHook
        {
            public Phone.Call.SimAvailability AvailHook(SimDescription selected, bool showFailDialog, out float ltrHit)
            {
                ClkTalk was = sClkTalk;
                sClkTalk = showFailDialog ? ClkRefusal(this, null, selected) : null;
                try { return AvailOrig(selected, showFailDialog, out ltrHit); }
                finally { sClkTalk = was; }
            }
            public Phone.Call.SimAvailability AvailOrig(SimDescription selected, bool showFailDialog, out float ltrHit) { ltrHit = 0f; return Phone.Call.SimAvailability.Available; }
        }

        public class ClkOutcomeHook
        {
            public Phone.Call.ConversationBehavior OutHook(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, bool showDialog, IMiniSimDescription who, bool showFailDialog)
            {
                ClkTalk was = sClkTalk;
                sClkTalk = showDialog ? ClkRefusal(this, prefix, who as SimDescription, "Rejected", "RejectedBadly") : null;
                try { return OutOrig(prefix, min, max, chanceMin, chanceMax, hit, showDialog, who, showFailDialog); }
                finally { sClkTalk = was; }
            }
            public Phone.Call.ConversationBehavior OutOrig(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, bool showDialog, IMiniSimDescription who, bool showFailDialog) { return Phone.Call.ConversationBehavior.Chat; }
        }

        // customAcceptanceTest is EA's protected delegate type, passed on as an object
        public class ClkInviteHook
        {
            public Phone.Call.ConversationBehavior InvHook(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, object customAcceptanceTest, SimDescription who, out bool bProceed)
            {
                ClkTalk was = sClkTalk;
                sClkTalk = ClkRefusal(this, prefix, who, "Rejected");
                try { return InvOrig(prefix, min, max, chanceMin, chanceMax, hit, customAcceptanceTest, who, out bProceed); }
                finally { sClkTalk = was; }
            }
            public Phone.Call.ConversationBehavior InvOrig(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, object customAcceptanceTest, SimDescription who, out bool bProceed) { bProceed = false; return Phone.Call.ConversationBehavior.Chat; }
        }

        public class ClkManyHook
        {
            public Phone.Call.ConversationBehavior ManyHook(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, object customAcceptanceTest, List<SimDescription> sims, SimDescription direct, out bool bProceed)
            {
                ClkTalk was = sClkTalk;
                sClkTalk = ClkRefusal(this, prefix, null, "Rejected", "RejectedAll");
                try { return ManyOrig(prefix, min, max, chanceMin, chanceMax, hit, customAcceptanceTest, sims, direct, out bProceed); }
                finally { sClkTalk = was; }
            }
            public Phone.Call.ConversationBehavior ManyOrig(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, object customAcceptanceTest, List<SimDescription> sims, SimDescription direct, out bool bProceed) { bProceed = false; return Phone.Call.ConversationBehavior.Chat; }
        }

        public class ClkOverHook
        {
            public Phone.Call.ConversationBehavior OverHook(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, object customAcceptanceTest, List<SimDescription> sims, SimDescription direct, out bool bProceed)
            {
                ClkTalk was = sClkTalk;
                sClkTalk = ClkRefusal(this, prefix, direct, "BringPetOverReject", "InviteHouseholdReject");
                try { return OverOrig(prefix, min, max, chanceMin, chanceMax, hit, customAcceptanceTest, sims, direct, out bProceed); }
                finally { sClkTalk = was; }
            }
            public Phone.Call.ConversationBehavior OverOrig(string prefix, float min, float max, float chanceMin, float chanceMax, float hit, object customAcceptanceTest, List<SimDescription> sims, SimDescription direct, out bool bProceed) { bProceed = false; return Phone.Call.ConversationBehavior.Chat; }
        }

        public class ClkFailHook
        {
            public static void FailHook(string interactionName)
            {
                ClkTalk was = sClkTalk;
                sClkTalk = ClkFailed(interactionName, null);
                try { FailOrig(interactionName); }
                finally { sClkTalk = was; }
            }
            public static void FailOrig(string interactionName) { }
        }

        public class ClkTextHook
        {
            public static void FailHook(string interactionName, Sim actor)
            {
                ClkTalk was = sClkTalk;
                sClkTalk = ClkFailed(interactionName, actor);
                try { FailOrig(interactionName, actor); }
                finally { sClkTalk = was; }
            }
            public static void FailOrig(string interactionName, Sim actor) { }
        }

        public class ClkGameHook
        {
            public bool PreHook()
            {
                ClkTalk was = sClkTalk, t = new ClkTalk();
                t.Sw = "freegamenote";
                t.Would = kClkGame;
                t.Title = Localization.LocalizeString(kClkGameKey, new object[0]);
                t.Who = ((InteractionInstance)(object)this).InstanceActor as Sim;
                t.Pic = t.Who == null ? ObjectGuid.InvalidObjectGuid : t.Who.ObjectId;
                t.Style = StyledNotification.NotificationStyle.kGameMessagePositive;
                sClkTalk = t;
                try { return PreOrig(); }
                finally { sClkTalk = was; }
            }
            public bool PreOrig() { return true; }
        }

        // ---- swipetell -------------------------------------------------------------------------------------------------------------

        public class ClkSwipeHook
        {
            public bool RunHook()
            {
                bool ok = RunOrig();
                if (!ok) ClkSwipeEnd((TraitFunctions.SwipeSomething)(object)this);
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // The order ended without loot. EA's menu gives this reason only when the Sim is on that lot already. A failed walk and an empty
        // room leave an exit reason; somebody who comes in later gets EA's thought balloon, and then there is an object to steal.
        public static void ClkSwipeEnd(TraitFunctions.SwipeSomething i)
        {
            try
            {
                Sim a = i.InstanceActor as Sim;
                if (a == null || i.Autonomous || !a.IsSelectable || sClkLoot.GetValue(i) != null || a.LotCurrent == null || a.HasExitReason(ExitReason.FailedToStart | ExitReason.Canceled)) return;
                LotLocation at = default(LotLocation);
                World.GetLotLocation((Vector3)sClkGoal.GetValue(i), ref at);
                foreach (Sim s in a.LotCurrent.GetSims())
                    if (s != a && s.RoomId == at.mRoom && s.RabbitHoleCurrent == null)
                    {
                        if (!ClkTry("swipetell", kClkSwipe)) return;
                        ClkNote = a.ShowTNSIfSelectable(Localization.LocalizeString(s.IsFemale, "Gameplay/ActorSystems/TraitFunctions/SwipeSomething:GreyedOutTooltip", new object[0]), StyledNotification.NotificationStyle.kGameMessageNegative, a.ObjectId);
                        ClkDone(ClkNote != null, kClkSwipe);
                        return;
                    }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClkSwipe + 2]++; }
        }
    }
}
