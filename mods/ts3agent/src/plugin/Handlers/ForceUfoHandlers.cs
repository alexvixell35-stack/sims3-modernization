using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/7300 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   ufoabductlot_force:    an NPC put on a community lot without a mailbox; trigger is EA's landing spot search of an abduction (never
    //                          queued). BROKEN = it throws.
    //   ufocrowdonce_force:    an invasion object that is never started; trigger is two pulses of EA's crowd call for one NPC. BROKEN = the
    //                          second pulse threw away the first "look at the UFO" and queued a new one. The queue is emptied at once.
    // undo removes the test UFO, jig and invasion object.
    public static partial class Handlers
    {
        static void RegisterForceUfo()
        {
            Dispatcher.Register("ufoabductlot_force", delegate (Args a) { return UffRun(a, 0); });
            Dispatcher.Register("ufocrowdonce_force", delegate (Args a) { return UffRun(a, 1); });
        }

        static readonly string[] kUffSwitch = { "ufoabductlot", "ufocrowdonce" };
        static readonly int[] kUffWould = { 62000, 62003 };
        const BindingFlags kUffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sUffBase;
        static bool sUffSet;
        // An idle adult human NPC on a lot; his actions are cancelled.
        static Sim UffPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate bool UffBoolFn();
        delegate void UffEnterFn(Sim s, ReactionBroadcaster rb);
        static readonly Type sUffPre = typeof(UFOInvasionSituation).GetNestedType("PreInvasionBehavior", kUffAll), sUffLook = typeof(UFOInvasionSituation).GetNestedType("CheckOutUFO", kUffAll);
        static readonly FieldInfo sUffJig = typeof(CarUFO.AbductSimA).GetField("mJig", kUffAll);
        static Sim sUffSim;
        static CarUFO sUffUfo;
        static CarUFO.AbductSimA sUffAbduct;
        static UFOInvasionSituation sUffInv;
        static bool sUffBug;
        static string sUffWhat;

        static InteractionInstance UffLook(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (sUffLook.IsInstanceOfType(i)) return i;
            return null;
        }

        static object UffRun(Args a, int part)
        {
            RequireLive();
            string sw = kUffSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { UffUndo(); sUffSet = true; UffSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sUffSet; UffUndo(); return r; }
            if (!sUffSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 62005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sUffBase = (int[])c.Clone(); UffTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sUffBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kUffWould[part];
            int would = c[ws] - sUffBase[ws], fixd = c[ws + 1] - sUffBase[ws + 1], err = c[ws + 2] - sUffBase[ws + 2];
            bool bug;
            string detail = UffRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void UffSetup(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                sUffUfo = GlobalFunctions.CreateObjectOutOfWorld("carUfo", ProductVersion.EP8) as CarUFO;
                if (sUffUfo == null) throw new McpException("no UFO object (Seasons is not installed)");
            }
            sUffSim = UffPick(null);
            r["sim"] = sUffSim.FullName;
            if (part == 0)
            {
                Lot park = null;
                foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot && l.FindMailbox() == null && !l.IsHouseboatLot()) { park = l; break; }
                if (park == null) throw new McpException("ufoabductlot_force: no community lot without a mailbox");
                sUffSim.SetPosition(park.EntryPoint());
                r["lot"] = park.Name;
            }
        }

        static void UffTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (sUffSim.LotCurrent == null || sUffSim.LotCurrent.FindMailbox() != null) throw new McpException("ufoabductlot_force: the NPC does not stand on a lot without a mailbox");
                sUffAbduct = (CarUFO.AbductSimA)CarUFO.AbductSimA.Singleton.CreateInstance(sUffUfo, UffPick(sUffSim), new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                sUffAbduct.SimToAbduct = sUffSim;
                string end;
                try { end = ((UffBoolFn)Delegate.CreateDelegate(typeof(UffBoolFn), sUffAbduct, typeof(CarUFO.AbductSimA).GetMethod("CreateAndPlaceJig", kUffAll)))() ? "found" : "none free"; }  // bind-ok: EA's concrete private method
                catch (NullReferenceException) { end = "script error"; sUffBug = true; }
                sUffWhat = "landing spot for a Sim on a community lot: " + end;
            }
            else
            {
                sUffInv = (UFOInvasionSituation)typeof(UFOInvasionSituation).GetConstructor(kUffAll, null, Type.EmptyTypes, null).Invoke(null);
                object pre = sUffPre.GetConstructor(kUffAll, null, Type.EmptyTypes, null).Invoke(null);
                typeof(ChildSituation<UFOInvasionSituation>).GetField("Parent", kUffAll).SetValue(pre, sUffInv);
                UffEnterFn enter = (UffEnterFn)Delegate.CreateDelegate(typeof(UffEnterFn), pre, sUffPre.GetMethod("EnterBroadcastRegion", kUffAll));  // bind-ok: EA's concrete private method
                enter(sUffSim, null);
                InteractionInstance first = UffLook(sUffSim);
                enter(sUffSim, null);
                InteractionInstance second = UffLook(sUffSim);
                sUffSim.InteractionQueue.CancelAllInteractions();
                if (first == null) throw new McpException("ufocrowdonce_force: the NPC's queue refused the look");
                sUffBug = second != first;
                sUffWhat = "second pulse replaced the first look at the UFO " + sUffBug;
            }
        }

        static string UffRead(int part, out bool bug)
        {
            bug = sUffBug;
            return sUffWhat;
        }

        static void UffUndo()
        {
            if (sUffAbduct != null)
            {
                GameObject jig = sUffJig.GetValue(sUffAbduct) as GameObject;
                if (jig != null) jig.Destroy();
            }
            if (sUffInv != null) sUffInv.Dispose();
            if (sUffUfo != null && !sUffUfo.HasBeenDestroyed) sUffUfo.Destroy();
            sUffAbduct = null; sUffInv = null; sUffUfo = null; sUffSim = null; sUffBug = false; sUffWhat = null;
            sUffSet = false; sUffBase = null;
        }
    }
}
