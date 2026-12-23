using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // rolelotpick_force (docs/5901 forced repro): {op: "trigger"|"read"}.
    //   trigger: an NPC in the world gets an explorer role object (no alarms, no outfit), one community lot counts as a landmark
    //            tomb and the explorer's motives include every venue's, all put back afterwards. EA's
    //            GoToLotThatSatisfiesMyRole.Run then runs 30 times; each pushed visit is cancelled at once.
    //   read:    "rolelotpick force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //            Off: passed rolls end at a venue (would > 0). On: every passed roll keeps the venues out (fixed > 0).
    public static partial class Handlers
    {
        static void RegisterForceRoleLotPick() { Dispatcher.Register("rolelotpick_force", ForceRoleLotPick); }

        delegate bool RlfqRunFn();
        static int[] sRlfqBase, sRlfqAfter;
        static string sRlfqFacts;
        static int sRlfqTomb, sRlfqVenue, sRlfqNone;

        static int[] RlfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49012) throw new McpException("ts3fixes counters missing or too short (need slot 49012)");
            return c;
        }

        static FieldInfo RlfqField(Type t, string n)
        {
            FieldInfo f = t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("rolelotpick_force: " + t.Name + "." + n + " not found");
            return f;
        }

        static object ForceRoleLotPick(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Sim npc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s.IsHuman && s.InWorld && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.SimDescription.AssignedRole == null && s.LotCurrent != null
                        && s.RabbitHoleCurrent == null && s.InteractionQueue != null && !s.SimDescription.IsServicePerson) { npc = s; break; }
                if (npc == null) throw new McpException("rolelotpick_force: no free NPC in the world");
                Lot tomb = null;
                List<CommodityKind> motives = new List<CommodityKind>();
                foreach (IMetaObject mo in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
                {
                    Lot lot = mo as Lot;
                    if (lot == null || lot == npc.LotCurrent) continue;
                    if (tomb == null && lot.LotType == LotType.Commercial) { tomb = lot; continue; }
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType());
                    if (t != null && t.OneShotMotives != null) foreach (CommodityKind k in t.OneShotMotives) if (!motives.Contains(k)) motives.Add(k);
                }
                if (tomb == null || motives.Count == 0) throw new McpException("rolelotpick_force: the world has no two public community lots");
                ConstructorInfo make = typeof(RoleExplorer).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (make == null) throw new McpException("rolelotpick_force: RoleExplorer() not found");
                RoleExplorer role = (RoleExplorer)make.Invoke(null);
                RlfqField(typeof(Role), "mWorld").SetValue(role, GameUtils.GetCurrentWorld());
                RlfqField(typeof(Role), "mType").SetValue(role, Role.RoleType.Explorer);
                RlfqField(typeof(Role), "mSim").SetValue(role, npc.SimDescription);
                RlfqField(typeof(Role), "mIsActive").SetValue(role, true);
                RoleData data = role.Data;
                if (data == null) throw new McpException("rolelotpick_force: no explorer role data (World Adventures not installed?)");
                FieldInfo fm = RlfqField(typeof(RoleData), "mMotives"), fl = RlfqField(typeof(Lot), "mCommercialSubType");
                object oldMotives = fm.GetValue(data), oldKind = fl.GetValue(tomb);
                int[] c = RlfqCounters();
                sRlfqTomb = 0; sRlfqVenue = 0; sRlfqNone = 0;
                try
                {
                    fm.SetValue(data, motives);
                    fl.SetValue(tomb, CommercialLotSubType.kEP1_LandmarkTomb);
                    npc.SimDescription.AssignedRole = role;
                    npc.InteractionQueue.CancelAllInteractions();
                    MethodInfo run = typeof(Sim.GoToLotThatSatisfiesMyRole).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                    if (run == null) throw new McpException("rolelotpick_force: GoToLotThatSatisfiesMyRole.Run not found");
                    sRlfqBase = (int[])c.Clone();
                    for (int i = 0; i < 30; i++)
                    {
                        InteractionInstance ii = ((InteractionDefinition)Sim.GoToLotThatSatisfiesMyRole.Singleton).CreateInstance(npc, npc, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                        RlfqRunFn go = (RlfqRunFn)Delegate.CreateDelegate(typeof(RlfqRunFn), ii, run);  // bind-ok: bound to the instance, a swapped method refuses Invoke
                        RlfqField(typeof(Role), "mFulfillingLotId").SetValue(role, 0uL);
                        go();
                        ulong id = (ulong)RlfqField(typeof(Role), "mFulfillingLotId").GetValue(role);
                        if (id == 0) sRlfqNone++; else if (id == tomb.LotId) sRlfqTomb++; else sRlfqVenue++;
                        npc.InteractionQueue.CancelAllInteractions();
                    }
                    sRlfqAfter = (int[])c.Clone();
                }
                finally
                {
                    fm.SetValue(data, oldMotives);
                    fl.SetValue(tomb, oldKind);
                    npc.SimDescription.AssignedRole = null;
                    npc.InteractionQueue.CancelAllInteractions();
                }
                sRlfqFacts = "30 explorer lot picks with " + tomb.Name + " as the landmark tomb: " + sRlfqTomb + " tomb, " + sRlfqVenue + " venue, " + sRlfqNone + " none (tuned tomb chance " + RoleExplorer.kChanceToGoToLandmarkTomb + ")";
                Dictionary<string, object> r0 = Util.Obj();
                r0["line"] = "rolelotpick force trigger: " + sRlfqFacts;
                return r0;
            }
            if (op != "read") throw new McpException("rolelotpick_force: op trigger|read");
            if (sRlfqAfter == null) throw new McpException("rolelotpick_force: run op trigger first");
            int would = sRlfqAfter[49010] - sRlfqBase[49010], fix = sRlfqAfter[49011] - sRlfqBase[49011], err = sRlfqAfter[49012] - sRlfqBase[49012];
            bool? on = ModOn("rolelotpick");
            string v = err > 0 ? "NOBUG" : on != true && would > 0 && fix == 0 ? "BROKEN" : on == true && fix > 0 && would == 0 && sRlfqTomb > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "rolelotpick force (switch " + (on == true ? "on" : "off") + "): " + sRlfqFacts + "; deltas would 49010=" + would + ", fixed 49011=" + fix + ", errors 49012=" + err + "; verdict: " + v;
            sRlfqAfter = null;
            return res;
        }
    }
}
