using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6402 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   wingshapeinherit_force: two NPCs made fairies with other wings; trigger rolls EA's Genetics.InheritWings 200 times.
    //                           BROKEN = no baby mixes one parent's colour with the other's shape; FIXED = some do.
    //   hoveralarmonce_force:   an NPC fairy with the Fairy Queen trait; trigger calls EA's AddHoveringFairies twice, as an early Pester
    //                           end does. BROKEN = the first alarm is still alive; FIXED = it is gone.
    //   wingswhilehidden_force: an NPC fairy shrunk to the true form (EA's HideHumanAndShowTrueForm); trigger grants new wings.
    //                           BROKEN = the wing effect runs on the hidden Sim; FIXED = it is stopped.
    //   traplaughlot_force:     an NPC fairy's trap triggered by an NPC on another lot with the same room id; the counters tell whether
    //                           EA's laugh ran.
    // undo takes back the trait, the true form, the trap and the occults.
    public static partial class Handlers
    {
        static readonly string[] kFwfSwitch = { "wingshapeinherit", "hoveralarmonce", "wingswhilehidden", "traplaughlot" };
        const int kFwfFirst = 53050;  // would / fixed / errors, three slots a switch
        const BindingFlags kFwfAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static Sim sFwfA, sFwfB;
        static bool sFwfFairyA, sFwfFairyB, sFwfQueen, sFwfHidden, sFwfGood;
        static BoobyTrapComponent sFwfTrap;
        static AlarmHandle sFwfOld = AlarmHandle.kInvalidHandle;
        static string sFwfDetail = "";
        static int[] sFwfBase;

        static void RegisterForceFairyWings()
        {
            Dispatcher.Register("wingshapeinherit_force", delegate (Args a) { return ForceFwf(a, 0); });
            Dispatcher.Register("hoveralarmonce_force", delegate (Args a) { return ForceFwf(a, 1); });
            Dispatcher.Register("wingswhilehidden_force", delegate (Args a) { return ForceFwf(a, 2); });
            Dispatcher.Register("traplaughlot_force", delegate (Args a) { return ForceFwf(a, 3); });
        }

        static int[] FwfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 53061) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static OccultFairy FwfFairy(Sim s) { return s.OccultManager.GetOccultType(OccultTypes.Fairy) as OccultFairy; }

        static object ForceFwf(Args a, int part)
        {
            RequireLive();
            string sw = kFwfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFwfA != null; FwfUndo(); return r; }
            if (op == "setup")
            {
                FwfUndo();
                List<Sim> npcs = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                        && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.Service == null && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                        && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Posture == s.Standing) npcs.Add(s);
                foreach (Sim x in npcs)
                {
                    foreach (Sim y in npcs)
                        if (x != y && (part != 3 || (x.LotCurrent != y.LotCurrent && x.GetRoomId(eRoomDefinition.LightBlocking) == y.GetRoomId(eRoomDefinition.LightBlocking)))) { sFwfA = x; sFwfB = y; break; }
                    if (sFwfA != null) break;
                }
                if (sFwfA == null) throw new McpException(sw + "_force: needs two standing adult NPCs without an occult" + (part == 3 ? ", on two lots with the same room id" : ""));
                sFwfA.InteractionQueue.CancelAllInteractions();
                sFwfA.Autonomy.IncrementAutonomyDisabled();
                sFwfFairyA = sFwfA.OccultManager.AddOccultType(OccultTypes.Fairy, true, false, false);
                if (part == 0) sFwfFairyB = sFwfB.OccultManager.AddOccultType(OccultTypes.Fairy, true, false, false);
                if (!sFwfFairyA || (part == 0 && !sFwfFairyB)) { FwfUndo(); throw new McpException(sw + "_force: could not make the NPC a fairy for the test"); }
                if (part == 1) sFwfQueen = !sFwfA.TraitManager.HasElement(TraitNames.FairyQueen) && sFwfA.TraitManager.AddHiddenElement(TraitNames.FairyQueen);
                if (part == 3)
                {
                    foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                    {
                        BoobyTrapComponent t = o is IBoobyTrap ? o.BoobyTrapComponent : null;
                        if (t != null && !t.TrapSet) { sFwfTrap = t; break; }
                    }
                    if (sFwfTrap == null) { FwfUndo(); throw new McpException("traplaughlot_force: no object that takes a booby trap"); }
                }
                r["first"] = sFwfA.FullName; r["second"] = sFwfB.FullName;
                return r;
            }
            if (sFwfA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                int[] start = (int[])FwfCounters().Clone();
                OccultFairy f = FwfFairy(sFwfA);
                if (part == 0)
                {
                    CASFairyData mom = (CASFairyData)sFwfA.SimDescription.SupernaturalData, dad = (CASFairyData)sFwfB.SimDescription.SupernaturalData;
                    mom.WingColor = new Vector3(0.2f, 0.4f, 0.6f); mom.WingType = WingTypes.FairyWingA;  // colours no mutation makes
                    dad.WingColor = new Vector3(0.6f, 0.4f, 0.2f); dad.WingType = WingTypes.FairyWingB;
                    int mixed = 0, inherited = 0;
                    for (int i = 0; i < 200; i++)
                    {
                        Vector3 color;
                        WingTypes shape;
                        Genetics.InheritWings(null, sFwfA.SimDescription, sFwfB.SimDescription, new Random(i), out color, out shape);
                        bool m = color == mom.WingColor, d = color == dad.WingColor;
                        if (m || d) inherited++;
                        if ((m && shape == dad.WingType) || (d && shape == mom.WingType)) mixed++;
                    }
                    sFwfGood = mixed > 0;
                    sFwfDetail = "mixed babies " + mixed + " of " + inherited + " that inherited";
                }
                else if (part == 1)
                {
                    FieldInfo h = typeof(OccultFairy).GetField("mHoveringFairiesAlarm", kFwfAll);
                    f.RemoveHoveringFairies();
                    f.AddHoveringFairies();
                    sFwfOld = (AlarmHandle)h.GetValue(f);
                    f.AddHoveringFairies();
                    sFwfGood = sFwfA.GetTimeLeft(sFwfOld, TimeUnit.Minutes) <= 0f;
                    sFwfDetail = "first swarm alarm gone " + sFwfGood;
                }
                else if (part == 2)
                {
                    f.FairyTrueForm = GlobalFunctions.CreateObjectOutOfWorld("accessoryFairyTrueForm", ProductVersion.EP7);
                    f.HideHumanAndShowTrueForm();
                    sFwfHidden = true;
                    f.GrantWings();
                    VisualEffect wings = (VisualEffect)typeof(OccultFairy).GetField("mWings", kFwfAll).GetValue(f);
                    sFwfGood = wings != null && !wings.HasEffectStarted();
                    sFwfDetail = "wings on the hidden Sim running " + (wings != null && wings.HasEffectStarted());
                }
                else
                {
                    sFwfTrap.TrapSetter = sFwfA.SimDescription.SimDescriptionId;
                    sFwfTrap.OnTrapTriggered(sFwfB);
                    sFwfGood = FwfCounters()[kFwfFirst + 10] > start[kFwfFirst + 10];
                    sFwfDetail = "trap spent " + !sFwfTrap.TrapSet + ", EA's laugh skipped " + sFwfGood;
                }
                sFwfBase = start;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int[] c = FwfCounters();
            int ws = kFwfFirst + part * 3;
            int would = c[ws] - sFwfBase[ws], fixd = c[ws + 1] - sFwfBase[ws + 1], err = c[ws + 2] - sFwfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && !sFwfGood ? "BROKEN" : fixd > 0 && would == 0 && sFwfGood ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFwfA.FullName + " " + sFwfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwfUndo()
        {
            if (sFwfTrap != null && sFwfTrap.TrapSet) sFwfTrap.ForceDisableTrap();
            if (sFwfA != null && !sFwfA.HasBeenDestroyed)
            {
                if (sFwfFairyA)
                {
                    OccultFairy f = FwfFairy(sFwfA);
                    if (sFwfHidden && f != null) f.ShowHumanAndHideTrueForm();
                    if (sFwfOld != AlarmHandle.kInvalidHandle) sFwfA.RemoveAlarm(sFwfOld);
                    if (f != null) f.RemoveHoveringFairies();
                    if (sFwfQueen) sFwfA.TraitManager.RemoveElement(TraitNames.FairyQueen);
                    sFwfA.OccultManager.RemoveOccultType(OccultTypes.Fairy);
                }
                sFwfA.Autonomy.DecrementAutonomyDisabled();
            }
            if (sFwfFairyB && sFwfB != null && !sFwfB.HasBeenDestroyed) sFwfB.OccultManager.RemoveOccultType(OccultTypes.Fairy);
            sFwfA = sFwfB = null; sFwfFairyA = sFwfFairyB = sFwfQueen = sFwfHidden = sFwfGood = false;
            sFwfTrap = null; sFwfOld = AlarmHandle.kInvalidHandle; sFwfDetail = ""; sFwfBase = null;
        }
    }
}
