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
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The staff of a resort (docs/9801). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   resortuniformheir  [85030-85032] the successor of an employee with a uniform of his own gets the uniform of the resort
    //   resortuniformorder [85033-85035] "assign uniform" for one employee works on one who has a uniform of his own
    //   resortfirstclerk   [85036-85038] the first employee of a new desk, bar or stand keeps the job
    //   resortcrewleave    [85039-85041] a maintenance worker who is sent home leaves
    //   resortstandowner   [85042-85044] guests can buy at a food stand the owner runs himself, and he goes on after each sale
    //   resortstandfood    [85045-85047] a food stand that came with the world has food
    public static partial class Fixes
    {
        const int kZcsHeir = 85030, kZcsDress = 85033, kZcsFirst = 85036, kZcsLeave = 85039, kZcsStand = 85042, kZcsFood = 85045;
        const BindingFlags kZcsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ZcsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ZcsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ZcsDone(string sw, bool there, int would)
        {
            PatchCounters()[there ? would + 1 : would + 2]++;
            if (!there) ZcsSay(sw + ": error: the changed state is not there");
        }

        static readonly Dictionary<string, bool> sZcsSaid = new Dictionary<string, bool>();

        // Each kind of error once per game start, with its text, in ts3native.log.
        static void ZcsSay(string line)
        {
            if (sZcsSaid.ContainsKey(line)) return;
            sZcsSaid[line] = true;
            DiagLine(line);
        }

        static void ZcsThrew(string sw, int would, Exception e)
        {
            PatchCounters()[would + 2]++;
            string kind = sw + e.GetType().Name;
            if (sZcsSaid.ContainsKey(kind)) return;
            sZcsSaid[kind] = true;
            DiagLine(sw + ": threw " + e);
        }

        static bool ZcsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sZcsInfo = typeof(ResortWorker).GetField("mWorkerInfo", kZcsAll), sZcsPool = typeof(Service).GetField("mPool", kZcsAll), sZcsGoof = typeof(ResortMaintenanceSituation).GetField("mHandle", kZcsAll),
            sZcsMenu = typeof(ResortFoodStand).GetField("mFoodDrinkQuality", kZcsAll);
        static readonly MethodInfo sZcsStop = typeof(ResortMaintenanceSituation).GetMethod("RemoveTimers", kZcsAll);
        static readonly Type sZcsAssign = typeof(ResortStaffedObjectComponent).GetNestedType("AssignResortUniform", kZcsAll), sZcsBuy = typeof(ResortFoodStand).GetNestedType("Buy_FoodFromResortFoodStand", kZcsAll),
            sZcsBuyDef = sZcsBuy != null ? sZcsBuy.GetNestedType("Definition", kZcsAll) : null, sZcsSale = typeof(ResortFoodStand).GetNestedType("BuyFoodWithResortFoodStand", kZcsAll),
            sZcsSaleDef = sZcsSale != null ? sZcsSale.GetNestedType("BuyFoodDefinition", kZcsAll) : null, sZcsSelf = typeof(ResortFoodStand).GetNestedType("DoItYourself", kZcsAll);
        static readonly FieldInfo sZcsRegister = sZcsSaleDef != null ? sZcsSaleDef.GetField("ResortRegister", kZcsAll) : null;

        static void ApplyResortStaffing()
        {
            bool heir = ShortcutOn("resortuniformheir"), first = ShortcutOn("resortfirstclerk");
            if ((heir || first) && ZcsHave("resortuniformheir", sZcsInfo, "ResortWorker.mWorkerInfo") && ZcsHave("resortfirstclerk", sZcsPool, "Service.mPool"))
                Patch(typeof(ResortWorker), "ValidateWorkersInternal", new Type[] { typeof(bool) }, typeof(ZcsNamesHook), "NamesHook", "NamesOrig");  // for resortuniformheir, resortfirstclerk
            if (ShortcutOn("resortuniformorder") && ZcsHave("resortuniformorder", sZcsAssign, "ResortStaffedObjectComponent.AssignResortUniform") && ZcsHave("resortuniformorder", sZcsInfo, "ResortWorker.mWorkerInfo"))
                Patch(sZcsAssign, "Run", Type.EmptyTypes, typeof(ZcsDressHook), "RunHook", "RunOrig");
            if (ShortcutOn("resortcrewleave") && ZcsHave("resortcrewleave", sZcsGoof, "ResortMaintenanceSituation.mHandle") && ZcsHave("resortcrewleave", sZcsStop, "ResortMaintenanceSituation.RemoveTimers"))
                Patch(typeof(ResortMaintenanceSituation), "SetToLeave", Type.EmptyTypes, typeof(ZcsLeaveHook), "LeaveHook", "LeaveOrig");
            if (ShortcutOn("resortstandowner") && ZcsHave("resortstandowner", sZcsBuyDef, "Buy_FoodFromResortFoodStand.Definition") && ZcsHave("resortstandowner", sZcsRegister, "BuyFoodDefinition.ResortRegister") && ZcsHave("resortstandowner", sZcsSelf, "ResortFoodStand.DoItYourself"))
            {
                Patch(sZcsBuyDef, "Test", new Type[] { typeof(Sim), typeof(ResortFoodStand), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(ZcsOpenHook), "TestHook", "TestOrig");
                Patch(sZcsBuy, "Run", Type.EmptyTypes, typeof(ZcsBuyHook), "RunHook", "RunOrig");
                Patch(sZcsSaleDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(ZcsSaleHook), "TestHook", "TestOrig");
                Patch(typeof(ResortWorker), "GetWorker", new Type[] { typeof(IGameObject) }, typeof(ZcsWhoHook), "WhoHook", "WhoOrig");
                Patch(sZcsSelf, "Run", Type.EmptyTypes, typeof(ZcsSelfHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("resortstandfood") && ZcsHave("resortstandfood", sZcsMenu, "ResortFoodStand.mFoodDrinkQuality"))
                Patch(typeof(ResortFoodStand), "GetAvailibleFoodGuids", new Type[] { typeof(BaseFoodStand.FoodType), typeof(Sim) }, typeof(ZcsFoodHook), "FoodHook", "FoodOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The one who was hired for an object without a name gets the name: he is at work and still in the pool.
        internal static bool ZcsKeeps(ulong wanted, ulong current, bool atWork, bool inPool) { return wanted == 0UL && current != 0UL && atWork && inPool; }

        // The owner goes back to the stand: his work was ended by a sale, not by the player, and nothing else is ordered.
        internal static bool ZcsBack(bool sale, bool cancelled, int otherOrders) { return sale && !cancelled && otherOrders == 0; }

        // ---- resortuniformheir, resortfirstclerk -------------------------------------------------------------------------

        // resortstaffpass (docs/2800) and resortstaffallvalid (docs/2807) swap the same method. This one has to be the outermost, so it is
        // installed after them (ApplyResortStaffing below both in Fixes.cs): resortstaffpass walks the list itself and does not call
        // the body it replaced, so a hook inside it would not run. It writes the same names as EA's body, and resortstaffallvalid
        // skips only a repeat that changes nothing; both are fine inside.
        public class ZcsNamesHook
        {
            public void NamesHook(bool removeOld)
            {
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = null;
                List<ResortWorker.WorkerInfo> hired = null, own = null;
                List<ulong> was = null;
                try
                {
                    all = sZcsInfo.GetValue(this) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo>;
                    if (all != null)
                        foreach (ResortWorker.WorkerInfo i in all.Values)
                        {
                            if (i.DesiredSimDescriptionID == 0UL && i.CurrentSimDescriptionID != 0UL)
                            {
                                SimDescription s = SimDescription.Find(i.CurrentSimDescriptionID);
                                List<SimDescription> pool = sZcsPool.GetValue(this) as List<SimDescription>;
                                if (!ZcsKeeps(0UL, i.CurrentSimDescriptionID, i.Situation != null, s != null && pool != null && pool.Contains(s))) continue;
                                if (hired == null) hired = new List<ResortWorker.WorkerInfo>();
                                hired.Add(i);
                                if (ShortcutOn("resortfirstclerk")) i.DesiredSimDescriptionID = i.CurrentSimDescriptionID;
                            }
                            else if (i.IsUsingCustomUniform)
                            {
                                if (own == null) { own = new List<ResortWorker.WorkerInfo>(); was = new List<ulong>(); }
                                own.Add(i); was.Add(i.DesiredSimDescriptionID);
                            }
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortfirstclerk", kZcsFirst, e); }
                NamesOrig(removeOld);
                ZcsNamesAfter(hired, own, was);
            }
            public void NamesOrig(bool removeOld) { }
        }

        // The game looks up the handler with the address behind the call: a try that starts directly after EA's body would also catch
        // what EA's body throws, count it as ours and swallow it. So the second half has its own method.
        static void ZcsNamesAfter(List<ResortWorker.WorkerInfo> hired, List<ResortWorker.WorkerInfo> own, List<ulong> was)
        {
            try
            {
                if (hired != null)
                    foreach (ResortWorker.WorkerInfo i in hired)
                        if (ShortcutOn("resortfirstclerk")) ZcsDone("resortfirstclerk", i.DesiredSimDescriptionID == i.CurrentSimDescriptionID, kZcsFirst);
                        else if (i.DesiredSimDescriptionID != i.CurrentSimDescriptionID) PatchCounters()[kZcsFirst]++;
                if (own != null)
                    for (int n = 0; n < own.Count; n++)
                    {
                        if (own[n].DesiredSimDescriptionID == was[n] || !ZcsTry("resortuniformheir", kZcsHeir)) continue;
                        own[n].IsUsingCustomUniform = false;  // as SetWorker does for one hired by hand
                        ZcsDone("resortuniformheir", !own[n].IsUsingCustomUniform, kZcsHeir);
                    }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ZcsThrew("resortuniformheir", kZcsHeir, e); }
        }

        // ---- resortuniformorder ------------------------------------------------------------------------------------------

        public class ZcsDressHook
        {
            // the same order on the Sim himself clears his own uniform first
            public bool RunHook()
            {
                try
                {
                    IGameObject o = ((InteractionInstance)(object)this).Target;
                    ResortStaffedObjectComponent c = o != null ? o.ResortStaffedObjectComponent : null;
                    ResortWorker w = c != null ? c.GetService() : null;
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = w != null ? sZcsInfo.GetValue(w) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo> : null;
                    ResortWorker.WorkerInfo i;
                    if (all != null && all.TryGetValue(o.ObjectId, out i) && i.IsUsingCustomUniform && ZcsTry("resortuniformorder", kZcsDress))
                    {
                        i.IsUsingCustomUniform = false;
                        ZcsDone("resortuniformorder", !i.IsUsingCustomUniform, kZcsDress);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortuniformorder", kZcsDress, e); }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- resortcrewleave ---------------------------------------------------------------------------------------------

        delegate void ZcsVoidFn();

        public class ZcsLeaveHook
        {
            // EA's own end of the shift (TimeUp) stops the alarms first; being sent home did not, and the next one put him back to work
            public void LeaveHook()
            {
                try
                {
                    if ((AlarmHandle)sZcsGoof.GetValue(this) != AlarmHandle.kInvalidHandle && ZcsTry("resortcrewleave", kZcsLeave))
                    {
                        ((ZcsVoidFn)Bind(typeof(ZcsVoidFn), this, sZcsStop))();
                        ZcsDone("resortcrewleave", (AlarmHandle)sZcsGoof.GetValue(this) == AlarmHandle.kInvalidHandle, kZcsLeave);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortcrewleave", kZcsLeave, e); }
                LeaveOrig();
            }
            public void LeaveOrig() { }
        }

        // ---- resortstandowner --------------------------------------------------------------------------------------------

        static GameObject sZcsAsk;  // the stand whose seller EA asks for next

        static Sim ZcsOwner(GameObject stand)
        {
            ResortStaffedObjectComponent c = stand != null ? stand.ResortStaffedObjectComponent : null;
            Sim s = c != null ? c.MoonlightingSim : null;
            return s != null && !s.HasBeenDestroyed && s.LotCurrent == stand.LotCurrent ? s : null;
        }

        public class ZcsWhoHook
        {
            public Sim WhoHook(IGameObject gameObject)
            {
                if (sZcsAsk != null && sZcsAsk == gameObject)
                {
                    sZcsAsk = null;
                    try { Sim s = ZcsOwner(gameObject as GameObject); if (s != null) return s; }
                    catch (ResetException) { throw; }
                    catch (Exception e) { ZcsThrew("resortstandowner", kZcsStand, e); }
                }
                return WhoOrig(gameObject);
            }
            public Sim WhoOrig(IGameObject gameObject) { return null; }
        }

        public class ZcsOpenHook
        {
            public bool TestHook(Sim a, ResortFoodStand target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try
                {
                    Sim s = ZcsOwner(target);
                    if (s != null)
                    {
                        if (s == a) return false;
                        if (ZcsTry("resortstandowner", kZcsStand)) { ZcsDone("resortstandowner", true, kZcsStand); return true; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortstandowner", kZcsStand, e); }
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, ResortFoodStand target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class ZcsBuyHook
        {
            public bool RunHook()
            {
                bool set = false;
                try
                {
                    GameObject o = ((InteractionInstance)(object)this).Target as GameObject;
                    if (ShortcutOn("resortstandowner") && ZcsOwner(o) != null) { sZcsAsk = o; set = true; }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortstandowner", kZcsStand, e); }
                try { return RunOrig(); }
                finally { if (set) sZcsAsk = null; }
            }
            public bool RunOrig() { return false; }
        }

        public class ZcsSaleHook
        {
            // both halves of the sale: the guest asks the owner, the owner serves the guest
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try
                {
                    if (a == null || target == null || a == target || !ShortcutOn("resortstandowner")) return false;
                    Sim s = ZcsOwner(sZcsRegister.GetValue(this) as GameObject);
                    return s != null && (s == target || s == a) || a.IsSelectable && ZcsServes(a, this);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortstandowner", kZcsStand, e); }
                return false;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // The owner's half stays valid after "Do it yourself" has ended for it: he is the actor of a sale at this stand.
        static bool ZcsServes(Sim a, object def)
        {
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList)
                if (i != null && (object)i.InteractionDefinition == def && sZcsSale.IsInstanceOfType(i) && i.LinkedInteractionInstance != null) return true;
            return false;
        }

        public class ZcsSelfHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try { ZcsGoOn((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortstandowner", kZcsStand, e); }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // An order of the player? EA's flag UserDirected is on all he picks in a pie menu and on what follows from it. The home button and
        // a yes to an invitation lack it, but have the level UserDirected. The reactions of EA have neither, though they are not
        // autonomous. A talk that another Sim begins gives him the other half of it, of the same level.
        internal static bool ZcsPlayers(bool autonomous, bool flag, bool level, bool otherHalf) { return !autonomous && (flag || level && !otherHalf); }

        // Did somebody cancel it? EA's queue marks it cancelled too when it takes it off for something more important, and a sale does that
        // (RemoveLowerPriorityInteractions, HigherPriorityNext). The reason is only the last one; a cancel by the player before the sale is
        // still among the exit reasons of the Sim.
        internal static bool ZcsCancelled(bool cancelled, ExitReason why, bool byPlayer) { return byPlayer || cancelled && why != ExitReason.HigherPriorityNext; }

        // A sale ends "Do it yourself" (EA pushes it in front of the seller): queue it again behind the sale.
        static void ZcsGoOn(InteractionInstance self)
        {
            Sim s = self.InstanceActor;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || !ShortcutOn("resortstandowner")) return;
            bool sale = false;
            int other = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null || i == self || i.Cancelled) continue;
                if (sZcsSale.IsInstanceOfType(i)) sale = true;
                else if (ZcsPlayers(i.Autonomous, i.GetInteractionParameters().UserDirected, i.GetPriority().Level == InteractionPriorityLevel.UserDirected, i is SocialInteractionB)) other++;
            }
            if (!ZcsBack(sale, ZcsCancelled(self.Cancelled, self.CancelledReason, s.HasExitReason(ExitReason.UserCanceled)), other)) return;
            InteractionInstance again = self.InteractionDefinition.CreateInstance(self.Target, s, self.GetPriority(), self.Autonomous, self.CancellableByPlayer);
            s.InteractionQueue.Add(again);
        }

        // ---- resortstandfood ---------------------------------------------------------------------------------------------

        public class ZcsFoodHook
        {
            // The world file leaves out the default (low) and is read back as "none": such a stand has nothing on its menu.
            public List<ushort> FoodHook(BaseFoodStand.FoodType foodType, Sim sim)
            {
                try
                {
                    if ((ResortFoodStand.FoodDrinkQuality)sZcsMenu.GetValue(this) == 0 && ZcsTry("resortstandfood", kZcsFood))
                    {
                        sZcsMenu.SetValue(this, ResortFoodStand.FoodDrinkQuality.Low);
                        ZcsDone("resortstandfood", (ResortFoodStand.FoodDrinkQuality)sZcsMenu.GetValue(this) == ResortFoodStand.FoodDrinkQuality.Low, kZcsFood);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { ZcsThrew("resortstandfood", kZcsFood, e); }
                return FoodOrig(foodType, sim);
            }
            public List<ushort> FoodOrig(BaseFoodStand.FoodType foodType, Sim sim) { return null; }
        }
    }
}
