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
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12282 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // pregdadback_force op census counts the unborn children in the world whose father is there but not known (pregdadback-save).
    public static partial class Handlers
    {
        static void RegisterForceBirths()
        {
            Dispatcher.Register("birthleftfollower_force", delegate (Args a) { return FbrtRun(a, 0); });
            Dispatcher.Register("pregdadback_force", delegate (Args a) { return FbrtRun(a, 1); });
            Dispatcher.Register("trasheatcancel_force", delegate (Args a) { return FbrtRun(a, 2); });
        }

        static readonly string[] kFbrtSwitch = { "birthleftfollower", "pregdadback", "trasheatcancel" };
        const int kFbrtFirst = 116093;
        const BindingFlags kFbrtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbrtBase;
        static bool sFbrtSet, sFbrtStopped;
        static Sim sFbrtMom, sFbrtDad, sFbrtPet;
        static TrashPile sFbrtPile;
        static Pregnancy.HaveBabyHospital sFbrtBirth;
        static InteractionInstance sFbrtMeal;
        static float sFbrtLiking;
        static bool sFbrtLikingSet;
        static AlarmHandle sFbrtAlarm = AlarmHandle.kInvalidHandle;
        static readonly List<SimDescription> sFbrtFamily = new List<SimDescription>();

        static FieldInfo FbrtField(Type t, string name)
        {
            FieldInfo f = t == null ? null : t.GetField(name, kFbrtAll);
            if (f == null) throw new McpException("setup: not found: " + (t == null ? "type" : t.Name) + "." + name);
            return f;
        }

        // An adult nobody plays, awake, on a lot, whose household has room for babies.
        static Sim FbrtPick(bool female)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.IsSleeping || s.Household == null || s.LotHome == null || s.Parent != null || !s.IsHuman) continue;
                SimDescription d = s.SimDescription;
                if (d.IsFemale != female || !d.YoungAdultOrAbove || d.Elder || d.IsPregnant || d.IsGhost || d.IsRobot || d.IsMummy || d.IsPlantSim || d.IsImaginaryFriend || s.Service != null || d.AssignedRole != null) continue;
                if (s.SimInRabbitHolePosture || female && s.Household.AllSimDescriptions.Count > 4 || !female && s.LotHome == sFbrtMom.LotHome) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException("setup: no idle adult " + (female ? "woman" : "man") + " nobody plays");
        }

        static void FbrtCouple()
        {
            sFbrtMom = FbrtPick(true);
            sFbrtDad = FbrtPick(false);
            sFbrtFamily.AddRange(sFbrtMom.Household.AllSimDescriptions);
            if (!Pregnancy.Start(sFbrtMom, sFbrtDad.SimDescription) || sFbrtMom.SimDescription.Pregnancy == null) throw new McpException("setup: no pregnancy");
        }

        static void FbrtSetup(int part)
        {
            if (part < 2) { FbrtCouple(); return; }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.Parent == null && (s.IsCat || s.IsADogSpecies) && s.SimDescription.AdultOrAbove && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) { sFbrtPet = s; break; }
            if (sFbrtPet == null) throw new McpException("setup: no cat or dog nobody plays");
            sFbrtPet.InteractionQueue.CancelAllInteractions();
            sFbrtPile = GlobalFunctions.CreateObjectOutOfWorld("TrashPileIndoor") as TrashPile;
            if (sFbrtPile == null) throw new McpException("setup: no rubbish made");
            sFbrtPile.TrashUnits = TrashPile.kTrashUnitsMedium;
            if (!GlobalFunctions.PlaceAtGoodLocation(sFbrtPile, new World.FindGoodLocationParams(sFbrtPet.Position), false)) throw new McpException("setup: no room for the rubbish");
            sFbrtPile.UpdateVisualState();
        }

        // One minute into the meal the pet is stopped, as by the player.
        static void FbrtStop()
        {
            if (sFbrtStopped || sFbrtPet == null || sFbrtPet.HasBeenDestroyed || sFbrtMeal == null || sFbrtPet.CurrentInteraction != sFbrtMeal || sFbrtMeal.mCurrentStateMachine == null) return;
            sFbrtStopped = true;
            sFbrtPet.AddExitReason(ExitReason.UserCanceled);
        }

        // The mother is in the hospital: the companion is put on her list and called off, and the birth is due. (On the list before, he
        // would travel with her.)
        static void FbrtBirth()
        {
            if (sFbrtStopped || sFbrtMom == null || sFbrtMom.HasBeenDestroyed || sFbrtDad.HasBeenDestroyed || sFbrtMom.CurrentInteraction != sFbrtBirth || !sFbrtMom.SimInRabbitHolePosture) return;
            sFbrtDad.InteractionQueue.CancelAllInteractions();
            if (sFbrtDad.LotCurrent == sFbrtBirth.Target.LotCurrent) return;  // he works or walks there: wait till he is gone
            sFbrtStopped = true;
            sFbrtBirth.AddFollower(sFbrtDad);
            sFbrtBirth.BabyShouldBeBorn = true;
        }

        static void FbrtTrigger(int part)
        {
            Pregnancy p = part < 2 ? sFbrtMom.SimDescription.Pregnancy : null;
            if (part == 0)
            {
                // the state after the companion's order was cancelled: he is on the list and somewhere else (FbrtBirth)
                RabbitHole hospital = RabbitHole.GetClosestRabbitHoleOfType(RabbitHoleType.Hospital, sFbrtMom.Position);
                if (hospital == null) throw new McpException("setup: no hospital in this town");
                // EA sends the father to the hospital when the two like each other enough, and then he is there and not elsewhere. After the first
                // arm they do, so their liking is put just under EA's gate; undo puts it back.
                Relationship rel = Relationship.Get(sFbrtMom, sFbrtDad, true);
                sFbrtLiking = rel.LTR.Liking;
                sFbrtLikingSet = true;
                rel.LTR.SetLiking((float)FbrtField(typeof(Pregnancy.HaveBabyHospital), "kLikingGateToGoToHospital").GetValue(null) - 5f);
                FbrtField(typeof(Pregnancy), "mMultipleBabiesMultiplier").SetValue(p, 100f);
                sFbrtMom.BuffManager.AddElement(BuffNames.BabyIsComing, Origin.FromPregnancy);
                sFbrtBirth = Pregnancy.HaveBabyHospital.Singleton.CreateInstance(hospital, sFbrtMom, new InteractionPriority(InteractionPriorityLevel.Pregnancy), false, false) as Pregnancy.HaveBabyHospital;
                if (!sFbrtMom.InteractionQueue.Add(sFbrtBirth)) throw new McpException("setup: the mother does not take the order");
                sFbrtAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, FbrtBirth, 1f, TimeUnit.Minutes, "Ts3Agent births repro", AlarmType.NeverPersisted, null);
                return;
            }
            if (part == 1)
            {
                FbrtField(typeof(Pregnancy), "mDad").SetValue(p, null);  // what Continue leaves when his body comes after hers
                p.HourlyCallback();
                return;
            }
            Type eat = typeof(TrashPile).GetNestedType("PetEat", kFbrtAll);
            InteractionDefinition d = (InteractionDefinition)FbrtField(eat, "Singleton").GetValue(null);
            sFbrtMeal = d.CreateInstance(sFbrtPile, sFbrtPet, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!sFbrtPet.InteractionQueue.Add(sFbrtMeal)) throw new McpException("setup: the pet does not take the order");
            sFbrtAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, FbrtStop, 1f, TimeUnit.Minutes, "Ts3Agent births repro", AlarmType.NeverPersisted, null);
        }

        static string FbrtRead(int part, out bool bug)
        {
            if (part == 0)
            {
                List<Sim> born = FbrtField(typeof(Pregnancy.HaveBabyHospital), "mNewborns").GetValue(sFbrtBirth) as List<Sim>;
                if (born == null) throw new McpException("setup: no baby yet, birth due " + sFbrtStopped + ", she is inside " + sFbrtMom.SimInRabbitHolePosture + ", the companion is at the hospital " + (sFbrtDad.LotCurrent == sFbrtBirth.Target.LotCurrent) + " and does " + (sFbrtDad.CurrentInteraction == null ? "nothing" : sFbrtDad.CurrentInteraction.GetType().Name) + ","
                    + " mother does " + (sFbrtMom.CurrentInteraction == null ? "nothing" : sFbrtMom.CurrentInteraction.GetType().Name));
                bug = sFbrtBirth.SimFollowers != null && sFbrtBirth.SimFollowers.Contains(sFbrtDad);
                int lost = 0;
                foreach (Sim b in born) if (b == null || b.HasBeenDestroyed) lost++;
                return "babies " + born.Count + ", lost " + lost + ", companion who never came on the mother's list " + bug + ", a baby in his arms " + (sFbrtDad.CarryingChildPosture != null);
            }
            if (part == 1)
            {
                Pregnancy p = sFbrtMom.SimDescription.Pregnancy;
                if (p == null) throw new McpException("setup: the pregnancy is gone");
                bug = p.Dad != sFbrtDad;
                return "an hour after he was lost the father is known " + !bug + ", another Sim " + (p.Dad != null && bug);
            }
            if (!sFbrtStopped) throw new McpException("setup: the pet has not begun to eat");
            if (!sFbrtPile.HasBeenDestroyed && sFbrtPet.CurrentInteraction == sFbrtMeal) throw new McpException("setup: the pet has not stopped yet");
            int left = sFbrtPile.HasBeenDestroyed ? 0 : sFbrtPile.TrashUnits;
            bug = left != TrashPile.kTrashUnitsMedium;
            return "a pet stopped in the first minutes at the rubbish: units left " + left + " of " + TrashPile.kTrashUnitsMedium;
        }

        static object FbrtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbrtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "census" && part == 1) { r["line"] = FbrtCensus(); return r; }
            if (op == "setup") { FbrtUndo(); sFbrtSet = true; FbrtSetup(part); r["ready"] = true; return r; }
            if (op == "undo") { r["undone"] = sFbrtSet; FbrtUndo(); return r; }
            if (!sFbrtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFbrtFirst + 8) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbrtBase = (int[])c.Clone(); FbrtTrigger(part); r["given"] = true; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbrtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbrtFirst + part * 3;
            int would = c[ws] - sFbrtBase[ws], fixd = c[ws + 1] - sFbrtBase[ws + 1], err = c[ws + 2] - sFbrtBase[ws + 2];
            bool bug;
            string detail = FbrtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static string FbrtCensus()
        {
            int n = 0, lost = 0;
            foreach (SimDescription d in Household.EverySimDescription())
            {
                if (d == null || d.Pregnancy == null || d.CreatedSim == null) continue;
                n++;
                SimDescription dad = d.Pregnancy.DadDescriptionId == 0 ? null : SimDescription.Find(d.Pregnancy.DadDescriptionId);
                if (dad != null && dad.CreatedSim != null && !dad.CreatedSim.HasBeenDestroyed && (d.Pregnancy.Dad == null || d.Pregnancy.Dad.HasBeenDestroyed)) lost++;
            }
            return "births census: pregnancies " + n + ", father there but not known " + lost;
        }

        static void FbrtUndo()
        {
            AlarmManager.Global.RemoveAlarm(sFbrtAlarm);
            sFbrtAlarm = AlarmHandle.kInvalidHandle;
            if (sFbrtLikingSet && sFbrtMom != null && !sFbrtMom.HasBeenDestroyed && sFbrtDad != null && !sFbrtDad.HasBeenDestroyed) Relationship.Get(sFbrtMom, sFbrtDad, true).LTR.SetLiking(sFbrtLiking);
            sFbrtLikingSet = false;
            if (sFbrtMom != null && !sFbrtMom.HasBeenDestroyed)
            {
                foreach (SimDescription d in new List<SimDescription>(sFbrtMom.Household.AllSimDescriptions))
                {
                    if (sFbrtFamily.Contains(d) || !d.Baby) continue;
                    if (d.CreatedSim != null) d.CreatedSim.Destroy();
                    sFbrtMom.Household.Remove(d);
                    d.Dispose();
                }
                if (sFbrtMom.SimDescription.Pregnancy != null) sFbrtMom.SimDescription.Pregnancy.ClearPregnancyData();
                sFbrtMom.BuffManager.RemoveElement(BuffNames.BabyIsComing);
                sFbrtMom.Autonomy.BabyIsComing = false;  // EA's copy of the moodlet, renewed only by her autonomy: till then every order would be refused (Common_Birth)
                sFbrtMom.SetObjectToReset();
            }
            if (sFbrtDad != null && !sFbrtDad.HasBeenDestroyed) sFbrtDad.SetObjectToReset();
            if (sFbrtPet != null && !sFbrtPet.HasBeenDestroyed) sFbrtPet.InteractionQueue.CancelAllInteractions();
            if (sFbrtPile != null && !sFbrtPile.HasBeenDestroyed) sFbrtPile.Destroy();
            sFbrtFamily.Clear();
            sFbrtMom = sFbrtDad = sFbrtPet = null; sFbrtPile = null; sFbrtBirth = null; sFbrtMeal = null; sFbrtBase = null;
            sFbrtSet = sFbrtStopped = false;
        }
    }
}
