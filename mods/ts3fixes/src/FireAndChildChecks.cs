using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of FireAndChild.cs (docs/12770). "make", "force", "clean" run in a task of their own; ask the same step again until the answer is there.
    // The test flames call nobody, do not spread and burn nothing. No clock, weather or tuning is touched.
    public static partial class Fixes
    {
        delegate string HfcStep(string what);
        delegate void HfcVoid();

        static readonly List<SimDescription> sHfcMade = new List<SimDescription>();
        static readonly List<Lot> sHfcLots = new List<Lot>();
        static readonly string[] sHfcSaid = new string[3];
        static Household sHfcFamily;
        static Lot sHfcLot;
        static Vector3 sHfcSpot;
        static InteractionInstance sHfcOrder;
        static string sHfcAnswer = "", sHfcAsked = "";
        static bool sHfcBusy, sHfcStop, sHfcWatching;  // sHfcStop: "clean" was asked while a step ran; the step cleans up itself

        static object HfcCheck(string sw, string what, int slot, HfcStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                head += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(head);
                return head;
            }
            if (sHfcBusy) { if (what == "clean") sHfcStop = true; return head + "running"; }
            if (sHfcAnswer.Length > 0 && sHfcAsked == key) return head + sHfcAnswer;  // asked again: the same answer
            sHfcBusy = true; sHfcStop = false;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { HfcRun(head, key, what, slot, step); }
                finally { sHfcBusy = false; }
            }));
            return head + "running";
        }

        static void HfcRun(string head, string key, string what, int slot, HfcStep step)
        {
            string said = "";
            try
            {
                if (what == "force") { int[] c = PatchCounters(); for (int i = 0; i < 10; i++) c[slot + i] = 0; }
                else said = HfcClean();
                if (what != "clean") said = step(what);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            if (sHfcStop && what != "clean") said += "; stopped: " + HfcClean();
            sHfcAnswer = said; sHfcAsked = key;
            DiagLine(head + said);
        }

        static readonly FieldInfo sHfcFires = typeof(FireManager).GetField("mFires", kInstAll), sHfcBurst = typeof(Fire).GetField("mFireAlarm", kInstAll);

        // Every flame the fire manager of the test lot knows, also one the game made itself. The lot had none when it was chosen, and a search of the lot
        // does not find a flame that was lit in the same step. The fire manager lets go of a flame after the next pause.
        static void HfcOut()
        {
            List<Fire> burning = sHfcLot == null || sHfcLot.FireManager == null ? null : (List<Fire>)sHfcFires.GetValue(sHfcLot.FireManager);
            if (burning == null) return;
            foreach (Fire f in new List<Fire>(burning)) if (f != null && !f.HasBeenDestroyed) f.ExtinguishFireNow(true);
        }

        static bool HfcBurns() { return sHfcLot.IsFireOnLot() || sHfcLot.FireManager != null && sHfcLot.FireManager.FireCount > 0; }

        // The test Sims stop burning.
        static void HfcCool()
        {
            foreach (SimDescription d in sHfcMade) if (d.CreatedSim != null) d.CreatedSim.BuffManager.RemoveElement(BuffNames.OnFire);
        }

        // Puts the fire out and waits until the game says nothing burns: "" or what still does. Cleaning waits also when "clean" stopped the step.
        static string HfcOutWait(bool cleaning)
        {
            for (int i = 0; i < 60 && (i == 0 || HfcBurns()) && (cleaning || !sHfcStop); i++) { HfcOut(); Simulator.Sleep(10); }
            return HfcBurns() ? HfcWhatBurns() : "";
        }

        static string HfcWhatBurns()
        {
            string who = "";
            foreach (Sim s in sHfcLot.GetAllActors()) if (FirefighterSituation.IsSimOnFire(s)) who += " " + s.FirstName;
            return "something still burns on the lot, flames " + (sHfcLot.FireManager == null ? 0 : sHfcLot.FireManager.FireCount) + ", burning Sims" + (who.Length == 0 ? " none" : who);
        }

        static string HfcClean()
        {
            string bad = "", burns = "";
            int n = sHfcMade.Count;
            try { if (sHfcLot != null) { HfcCool(); burns = HfcOutWait(true); if (burns.Length > 0) bad += " " + burns; } }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " flame " + e.GetType().Name; }
            try { if (sHfcWatching && sHfcLot != null && sHfcLot.Household != null) HfcWatchOff(sHfcLot.Household); }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " watch " + e.GetType().Name; }
            for (int i = n - 1; i >= 0; i--)  // the toddler is made last and goes first
            {
                SimDescription d = sHfcMade[i];
                try
                {
                    Sim s = d.CreatedSim;
                    d.IsZombie = false;
                    if (s != null) { s.BuffManager.RemoveElement(BuffNames.OnFire); s.InteractionQueue.CancelAllInteractions(); s.Destroy(); }
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            }
            sHfcMade.Clear();
            sHfcFamily = null; sHfcOrder = null; sHfcWatching = false; sHfcAnswer = ""; sHfcAsked = "";
            if (burns.Length == 0) sHfcLot = null;  // while it burns the next "make" cleans again
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static SimDescription HfcDesc(CASAgeGenderFlags age, Household h)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Hfc" + sHfcMade.Count; d.LastName = "Flametest";
            sHfcMade.Add(d);
            h.Add(d);
            return d;
        }

        static Sim HfcBorn(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();
            s.Motives.MaxEverything();
            return s;
        }

        static Sim HfcSim(int i) { return i < sHfcMade.Count ? sHfcMade[i].CreatedSim : null; }

        static bool HfcGround(Vector3 near, float radius, Lot lot, out Vector3 pos)
        {
            Vector3 fwd;
            near.y = World.GetTerrainHeight(near.x, near.z);
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(near);
            f.RequiredRoomID = 0;
            f.MaximumSearchRadius = radius;
            return GlobalFunctions.FindGoodLocation(HfcSim(0), f, out pos, out fwd) && World.IsPositionOutside(pos) && LotManager.GetLotAtPoint(pos) == lot
                && Math.Abs(pos.y - World.GetTerrainHeight(pos.x, pos.z)) < 0.3f;
        }

        // A flame of the game's fire manager that calls nobody, rings no alarm, does not grow and pays no insurance.
        static Fire HfcLight(Lot lot, Vector3 at)
        {
            LotLocation loc = LotLocation.Invalid;
            if (World.GetLotLocation(at, ref loc) != lot.LotId || loc.mLevel != 0 || Fire.GetObjectsOnFloor(lot.LotId, loc, true).Count > 0) return null;
            FireManager m = lot.FireManager;
            typeof(FireManager).GetField("mAlertPlayerChecked", kInstAll).SetValue(m, true);
            typeof(FireManager).GetField("mSmokeDetectorWentOff", kInstAll).SetValue(m, true);
            typeof(FireManager).GetField("mHouseholdValuePreFire", kInstAll).SetValue(m, 0);
            Fire f = m.CreateFire(lot.LotId, loc);
            if (f == null) return null;
            typeof(Fire).GetField("mLotId", kInstAll).SetValue(f, lot.LotId);
            typeof(Fire).GetField("mLotLocation", kInstAll).SetValue(f, loc);
            HfcQuiet(m);
            HfcSmolder(f);
            return f;
        }

        // Without its own alarm a new flame only smolders: it never bursts into full flames (10 minutes), and only those spread and burn things.
        static void HfcSmolder(Fire f)
        {
            f.RemoveAlarm((AlarmHandle)sHfcBurst.GetValue(f));
            sHfcBurst.SetValue(f, AlarmHandle.kInvalidHandle);
        }

        static void HfcQuiet(FireManager m)
        {
            ReactionBroadcaster b = typeof(FireSource).GetField("mReactToFire", kInstAll).GetValue(m.FireSource) as ReactionBroadcaster;
            if (b != null) b.Dispose();
        }

        // A new fire gets its voice at its first own moment: silence it again after that.
        static void HfcSettle(Lot l)
        {
            Simulator.Sleep(1);
            if (l.FireManager != null && l.FireManager.FireSource != null) HfcQuiet(l.FireManager);
        }

        // Empty ground, nobody there.
        static bool HfcFree(Lot l)
        {
            if (l.IsWorldLot || l == LotManager.ActiveLot || l.LotType == LotType.Tutorial || l.ResortManager != null || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot || l.Household != null
                || l.FireManager == null || l.FireManager.FireCount > 0 || l.CommercialLotSubType == CommercialLotSubType.kEP1_HiddenTomb) return false;
            foreach (Sim s in l.GetAllActors()) if (s != null) return false;
            return l.CountObjects<Door>() == 0;
        }

        // ---- putdowninfire ----

        static string HfcPutMake()
        {
            int lots = 0;
            sHfcFamily = Household.Create();
            sHfcFamily.Name = "Flametest";
            SimDescription pd = HfcDesc(CASAgeGenderFlags.YoungAdult, sHfcFamily), cd = HfcDesc(CASAgeGenderFlags.Toddler, sHfcFamily);
            sHfcLots.Clear();
            foreach (Lot l in LotManager.AllLots) if (HfcFree(l)) sHfcLots.Add(l);
            for (; lots < sHfcLots.Count && lots < 12; lots++)
            {
                if (sHfcStop) return "stopped, ready False";
                if (HfcTryLot(sHfcLots[lots], pd, cd)) return "ready True, a mother and a toddler on " + sHfcLot.Name;
                sHfcLot = null;
            }
            return "no empty lot with room for a fire, " + lots + " lots, ready False";
        }

        static bool HfcTryLot(Lot l, SimDescription pd, SimDescription cd)
        {
            Vector3 mid = (l.Corners[0] + l.Corners[1] + l.Corners[2] + l.Corners[3]) / 4f, pos;
            mid.y = World.GetTerrainHeight(mid.x, mid.z);
            if (pd.CreatedSim == null) HfcBorn(pd, mid);
            if (cd.CreatedSim == null) HfcBorn(cd, mid + new Vector3(1f, 0f, 0f));
            if (pd.CreatedSim == null || cd.CreatedSim == null || !HfcGround(mid, 6f, l, out pos)) return false;
            sHfcLot = l; sHfcSpot = pos;
            bool ok = HfcFlameNear();
            HfcSettle(l);
            HfcOut();
            return ok;
        }

        static bool HfcFlameNear()
        {
            for (int k = 0; k < 8; k++)
                if (HfcLight(sHfcLot, sHfcSpot + new Vector3(8f * (float)Math.Cos(k * Math.PI / 4), 0f, 8f * (float)Math.Sin(k * Math.PI / 4))) != null) return true;
            return false;
        }

        // The toddler in the mother's arms, on the spot, nothing burning. "" or what is missing.
        static string HfcTake()
        {
            Sim her = HfcSim(0), child = HfcSim(1);
            if (her == null || child == null || sHfcLot == null) return "the test Sims are gone";
            her.BuffManager.RemoveElement(BuffNames.OnFire);
            her.SimDescription.IsZombie = false;
            her.InteractionQueue.CancelAllInteractions();
            child.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 60 && (her.CurrentInteraction != null || child.CurrentInteraction != null); i++) Simulator.Sleep(10);
            if (her.CurrentInteraction != null || child.CurrentInteraction != null) return "an old order does not end, she " + HfcDoes(her) + ", the toddler " + HfcDoes(child);
            string burns = HfcOutWait(false);
            if (burns.Length > 0) return burns;
            her.Motives.MaxEverything(); child.Motives.MaxEverything();
            if (her.CarryingChildPosture == null)
            {
                her.SetPosition(sHfcSpot);
                child.SetPosition(sHfcSpot + her.ForwardVector);
                Simulator.Sleep(5);
                if (!her.InteractionQueue.Add(HfcLift.Singleton.CreateInstance(child, her, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) return "the order to pick up was refused";
                for (int i = 0; i < 60 && (her.CarryingChildPosture == null || her.InteractionQueue.Count > 0); i++) Simulator.Sleep(10);
            }
            if (her.CarryingChildPosture == null || her.CarryingChildPosture.Child != child) return "the toddler is not in her arms, she " + HfcDoes(her);
            if (her.LotCurrent != sHfcLot) return "she is not on the lot";
            return sHfcLot.IsFireOnLot() ? "something burns already" : "";
        }

        static string HfcDoes(Sim s) { return "does " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name); }

        // The game lets only a Sim's own task start her idles, so she picks the toddler up by an order of her own.
        [DoesntRequireTuning]
        public class HfcLift : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, HfcLift>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            protected override bool Run()
            {
                if (Actor.CarryingChildPosture == null) ChildUtils.CarryChild(Actor, Target, true);
                return true;
            }
        }

        static bool HfcOtherRefused()
        {
            InteractionDefinition d = (InteractionDefinition)typeof(PutDownChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.Snuggle").GetField("Singleton", kStaticAll).GetValue(null);
            return !d.CreateInstance(HfcSim(1), HfcSim(0), new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test();
        }

        static InteractionInstance HfcWalk()
        {
            InteractionDefinition d = (InteractionDefinition)typeof(PutDownChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.TeachToWalk").GetField("Singleton", kStaticAll).GetValue(null);
            return d.CreateInstance(HfcSim(1), HfcSim(0), new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // "Teach to Walk" is built on PutDownChild: it must stay refused, and its child's half must be left alone.
        static bool HfcWalkRefused()
        {
            InteractionInstance walk = HfcWalk();
            SocialInteractionB half = new CarriedChildInteractionB.Definition("Hfc").CreateInstance(HfcSim(0), HfcSim(1), walk.GetPriority(), false, true) as SocialInteractionB;
            return half != null && !walk.Test() && !HfcCase((SocialInteraction)walk, half);
        }

        static string HfcWalkWhy()
        {
            InteractionInstance walk = HfcWalk();
            InteractionInstanceParameters p = walk.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return walk.InteractionDefinition.Test(ref p, ref tip).ToString();
        }

        static bool HfcStillCarries() { Sim s = HfcSim(0); return s != null && s.CarryingChildPosture != null; }

        static bool HfcPanics() { Sim s = HfcSim(0); return s != null && s.CurrentInteraction != null && s.CurrentInteraction.InteractionDefinition == Sim.OnFirePanic.Singleton; }

        static bool HfcPush()
        {
            sHfcOrder = PutDownChild.Singleton.CreateInstance(HfcSim(1), HfcSim(0), new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return HfcSim(0).InteractionQueue.Add(sHfcOrder);
        }

        static void HfcWait(float minutes, bool panic)
        {
            long end = SimClock.CurrentTicks + SimClock.ConvertToTicks(minutes, TimeUnit.Minutes);
            while (SimClock.CurrentTicks < end && (HfcStillCarries() || panic && !HfcPanics()) && !sHfcStop) Simulator.Sleep(10);
        }

        // She sets nothing else on fire.
        static void HfcNoSpread(Sim s)
        {
            BuffInstance b = s.BuffManager.GetElement(BuffNames.OnFire);
            s.RemoveAlarm((AlarmHandle)b.GetType().GetField("SpreadFireAlarmHandle", kInstAll).GetValue(b));
        }

        // 0 she burns, 1 she is a zombie, 2 a flame 8 m away. The line starts with "down True" or "down False" when the case was real, else with "premise".
        static string HfcOne(int kind)
        {
            string miss = HfcTake();
            if (miss.Length > 0) return "premise: " + miss;
            bool before = HfcOtherRefused();
            if (!HfcWalk().Test()) return "premise: teaching to walk is refused already, " + HfcWalkWhy();
            if (kind == 0)
            {
                HfcSim(0).BuffManager.AddElement(BuffNames.OnFire, Origin.FromFirewalkPit);  // with this origin the game leaves the camera alone
                if (!FirefighterSituation.IsSimOnFire(HfcSim(0))) return "premise: she did not catch fire";
                HfcNoSpread(HfcSim(0));
                if (!HfcSim(0).InteractionQueue.HasInteractionOfType(Sim.OnFirePanic.Singleton))
                    HfcSim(0).InteractionQueue.Add(Sim.OnFirePanic.Singleton.CreateInstance(HfcSim(0), HfcSim(0), new InteractionPriority(InteractionPriorityLevel.Fire, 7f), false, false));
                if (sHfcLot.FireManager.FireCount > 0) return "premise: the lot burns too";
            }
            else if (kind == 1)
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP7)) return "premise: Supernatural is not installed";
                HfcSim(0).SimDescription.IsZombie = true;
            }
            else if (!HfcFlameNear()) return "premise: no place for the flame";
            HfcSettle(sHfcLot);
            bool refused = HfcOtherRefused(), lesson = HfcWalkRefused();
            string why = HfcWalkWhy();
            if (kind > 0) HfcPush();
            HfcWait(25f, kind == 0);  // the moodlet kills after 60 minutes
            string line = "down " + !HfcStillCarries() + ", another order refused " + refused + ", teaching to walk refused " + lesson;
            if (kind == 0) line += ", panics " + HfcPanics();
            if (kind == 2) line += ", 2 m or more from the flame " + (!HfcStillCarries() && HfcFlame(HfcSim(1)) >= 2f);
            DiagLine("putdowninfire case " + kind + ": " + line + ", flame " + HfcFlame(HfcSim(1)).ToString("0.0") + " m, flames on the lot " + sHfcLot.FireManager.FireCount + ", the other order refused before this " + before + ", teaching to walk refused for " + why + ", she " + HfcDoes(HfcSim(0)));
            return line;
        }

        static string HfcPutStep(string what)
        {
            if (what == "make") return HfcPutMake();
            for (int k = 0; k < 3; k++) { sHfcSaid[k] = null; sHfcSaid[k] = HfcOne(k); }
            HfcTakeDown();
            return HfcPutSay();
        }

        static void HfcTakeDown()
        {
            HfcOut();
            if (HfcSim(0) != null) { HfcSim(0).SimDescription.IsZombie = false; HfcSim(0).BuffManager.RemoveElement(BuffNames.OnFire); }
        }

        static string HfcPutSay()
        {
            string all = "she burns: " + sHfcSaid[0] + "; a zombie: " + sHfcSaid[1] + "; a flame 8 m away: " + sHfcSaid[2];
            bool bad = true, good = true;
            foreach (string s in sHfcSaid)
            {
                bad &= s.StartsWith("down False, another order refused True, teaching to walk refused True", StringComparison.Ordinal);
                good &= s.StartsWith("down True, another order refused True, teaching to walk refused True", StringComparison.Ordinal);
            }
            good &= sHfcSaid[0].EndsWith("panics True", StringComparison.Ordinal) && sHfcSaid[2].EndsWith("flame True", StringComparison.Ordinal);
            return all + HfcVerdict("putdowninfire", kHfcPut, bad, good);
        }

        static string HfcVerdict(string sw, int slot, bool bad, bool good)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : !on && bad && c[slot] > 0 && c[slot + 1] == 0 ? "BROKEN" : !on && good ? "NOBUG" : on && good && c[slot + 1] > 0 && c[slot] == 0 ? "FIXED" : "WRONG");
        }

        // ---- firewatch ----

        static readonly FieldInfo sHfcWatch = typeof(Household).GetField("mbHouseholdUnderSocialServiceWatch", kInstAll), sHfcAlarm = typeof(Household).GetField("mSocialWorkerTrigger", kInstAll);

        static Service HfcWorker()
        {
            PropertyInfo p = typeof(Household).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse").GetProperty("Instance", kStaticAll);
            return p == null ? null : p.GetValue(null, null) as Service;
        }

        static void HfcWatchOff(Household h)
        {
            Service w = HfcWorker();
            if (w != null && w.IsServiceRequested(h.LotHome)) w.MakeServiceRequest(h.LotHome, false, ObjectGuid.InvalidObjectGuid);
            h.ResetSocialWorkerTrigger();
        }

        static Household HfcPlayed() { Sim a = Sim.ActiveActor; return a == null || a.SimDescription == null ? null : a.SimDescription.Household; }

        static string HfcWatchMake()
        {
            Household h = HfcPlayed();
            if (h == null || !h.IsActive || h.LotHome == null) return "no played family with a home, ready False";
            if (h.CurrentMembers.Count >= 8) return "the played family is full, ready False";
            Service w = HfcWorker();
            if (w == null || sHfcWatch == null || sHfcAlarm == null) return "no social worker service or a field is missing, ready False";
            if ((bool)sHfcWatch.GetValue(h) || w.IsServiceRequested(h.LotHome) || w.IsAnySimAssignedToLot(h.LotHome)) return "the family is watched already, ready False";
            if (h.LotHome.FireManager == null || h.LotHome.FireManager.FireCount > 0 || h.LotHome.IsFireOnLot()) return "the home burns already, ready False";
            foreach (Sim s in h.AllActors) if (s.IsPetBelowSocialWorkerThresholds() || s.IsChildBelowSocialWorkerThresholds()) return s.FirstName + " is starving already, ready False";
            sHfcLot = h.LotHome;
            SimDescription d = HfcDesc(CASAgeGenderFlags.Toddler, h);
            Vector3 mid = h.LotHome.Corners[0] * 0.8f + h.LotHome.Corners[2] * 0.2f;
            mid.y = World.GetTerrainHeight(mid.x, mid.z);
            return HfcBorn(d, mid) == null ? "no test toddler, ready False" : "ready True, a toddler in the played family";
        }

        // Arms the game's watch for the toddler and lets it judge at once, in one step without a pause.
        static string HfcJudge(bool fire)
        {
            Household h = HfcPlayed();
            Sim child = HfcSim(0);
            if (h == null || child == null || child.Household != h) return "premise: the toddler is gone";
            HfcWatchOff(h);
            child.Motives.SetValue(CommodityKind.Hunger, -95f);
            if (!child.IsChildBelowSocialWorkerThresholds()) return "premise: the toddler is not hungry enough";
            if (h.LotHome.IsFireOnLot() != fire) return "premise: fire on the lot " + !fire;
            HfcWatchOff(h);  // the hunger may have started one
            sHfcWatching = true;
            h.SetSocialWorkerTrigger(child, CommodityKind.Hunger);
            if (!(bool)sHfcWatch.GetValue(h)) return "premise: no watch started";
            ((HfcVoid)Bind(typeof(HfcVoid), h, typeof(Household).GetMethod("TriggerSocialWorkerForChildAbuse", kInstAll, null, Type.EmptyTypes, null)))();
            bool asked = HfcWorker().IsServiceRequested(h.LotHome), watch = (bool)sHfcWatch.GetValue(h);
            float left = watch ? AlarmManager.Global.GetTimeLeft((AlarmHandle)sHfcAlarm.GetValue(h), TimeUnit.Hours) : 0f;
            HfcWatchOff(h);
            child.Motives.MaxEverything();
            return "social worker sent " + asked + ", watch goes on " + watch + ", hours left " + left.ToString("0.0");
        }

        static bool HfcHomeFlame()
        {
            for (int side = 0; side < 4; side++)
                for (int k = 2; k < 9; k++)
                {
                    Vector3 p = sHfcLot.Corners[side] * (k / 10f) + sHfcLot.Corners[(side + 2) % 4] * (1f - k / 10f);
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    if (World.IsPositionOutside(p) && HfcLight(sHfcLot, p) != null) return true;
                }
            return false;
        }

        static string HfcWatchStep(string what)
        {
            if (what == "make") return HfcWatchMake();
            if (sHfcLot == null || HfcSim(0) == null) return "premise: not set up; verdict: WRONG";
            if (!HfcHomeFlame()) return "premise: no free place outside for a flame; verdict: WRONG";
            sHfcSaid[0] = HfcJudge(true);
            HfcSettle(sHfcLot);
            string burns = HfcOutWait(false);
            sHfcSaid[1] = burns.Length > 0 ? "premise: " + burns : HfcJudge(false);
            // The first half is judged by itself. The second only says so when the game did the wrong thing, not when its premise was missing.
            bool missing = sHfcSaid[1].StartsWith("premise", StringComparison.Ordinal), after = missing || sHfcSaid[1].StartsWith("social worker sent True, watch goes on False", StringComparison.Ordinal);
            return "the home burns: " + sHfcSaid[0] + "; the fire is out: " + sHfcSaid[1] + (missing ? ", not judged" : "")
                + HfcVerdict("firewatch", kHfcWatch, after && sHfcSaid[0].StartsWith("social worker sent True", StringComparison.Ordinal),
                    after && sHfcSaid[0].StartsWith("social worker sent False, watch goes on True, hours left 4", StringComparison.Ordinal));
        }

        public static object PutDownInFireCheck(string what) { return HfcCheck("putdowninfire", what, kHfcPut, HfcPutStep); }
        public static object FireWatchCheck(string what) { return HfcCheck("firewatch", what, kHfcWatch, HfcWatchStep); }
    }
}
