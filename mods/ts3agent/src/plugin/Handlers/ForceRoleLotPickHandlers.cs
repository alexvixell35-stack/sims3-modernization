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

        delegate bool RlfRunFn();
        static int[] sRlfBase, sRlfAfter;
        static string sRlfFacts;
        static int sRlfTomb, sRlfVenue, sRlfNone;

        static int[] RlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49012) throw new McpException("ts3fixes counters missing or too short (need slot 49012)");
            return c;
        }

        static FieldInfo RlfField(Type t, string n)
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
                RlfField(typeof(Role), "mWorld").SetValue(role, GameUtils.GetCurrentWorld());
                RlfField(typeof(Role), "mType").SetValue(role, Role.RoleType.Explorer);
                RlfField(typeof(Role), "mSim").SetValue(role, npc.SimDescription);
                RlfField(typeof(Role), "mIsActive").SetValue(role, true);
                RoleData data = role.Data;
                if (data == null) throw new McpException("rolelotpick_force: no explorer role data (World Adventures not installed?)");
                FieldInfo fm = RlfField(typeof(RoleData), "mMotives"), fl = RlfField(typeof(Lot), "mCommercialSubType");
                object oldMotives = fm.GetValue(data), oldKind = fl.GetValue(tomb);
                int[] c = RlfCounters();
                sRlfTomb = 0; sRlfVenue = 0; sRlfNone = 0;
                try
                {
                    fm.SetValue(data, motives);
                    fl.SetValue(tomb, CommercialLotSubType.kEP1_LandmarkTomb);
                    npc.SimDescription.AssignedRole = role;
                    npc.InteractionQueue.CancelAllInteractions();
                    MethodInfo run = typeof(Sim.GoToLotThatSatisfiesMyRole).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                    if (run == null) throw new McpException("rolelotpick_force: GoToLotThatSatisfiesMyRole.Run not found");
                    sRlfBase = (int[])c.Clone();
                    for (int i = 0; i < 30; i++)
                    {
                        InteractionInstance ii = ((InteractionDefinition)Sim.GoToLotThatSatisfiesMyRole.Singleton).CreateInstance(npc, npc, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                        RlfRunFn go = (RlfRunFn)Delegate.CreateDelegate(typeof(RlfRunFn), ii, run);  // bind-ok: bound to the instance, a swapped method refuses Invoke
                        RlfField(typeof(Role), "mFulfillingLotId").SetValue(role, 0uL);
                        go();
                        ulong id = (ulong)RlfField(typeof(Role), "mFulfillingLotId").GetValue(role);
                        if (id == 0) sRlfNone++; else if (id == tomb.LotId) sRlfTomb++; else sRlfVenue++;
                        npc.InteractionQueue.CancelAllInteractions();
                    }
                    sRlfAfter = (int[])c.Clone();
                }
                finally
                {
                    fm.SetValue(data, oldMotives);
                    fl.SetValue(tomb, oldKind);
                    npc.SimDescription.AssignedRole = null;
                    npc.InteractionQueue.CancelAllInteractions();
                }
                sRlfFacts = "30 explorer lot picks with " + tomb.Name + " as the landmark tomb: " + sRlfTomb + " tomb, " + sRlfVenue + " venue, " + sRlfNone + " none (tuned tomb chance " + RoleExplorer.kChanceToGoToLandmarkTomb + ")";
                Dictionary<string, object> r0 = Util.Obj();
                r0["line"] = "rolelotpick force trigger: " + sRlfFacts;
                return r0;
            }
            if (op != "read") throw new McpException("rolelotpick_force: op trigger|read");
            if (sRlfAfter == null) throw new McpException("rolelotpick_force: run op trigger first");
            int would = sRlfAfter[49010] - sRlfBase[49010], fix = sRlfAfter[49011] - sRlfBase[49011], err = sRlfAfter[49012] - sRlfBase[49012];
            bool? on = ModOn("rolelotpick");
            string v = err > 0 ? "NOBUG" : on != true && would > 0 && fix == 0 ? "BROKEN" : on == true && fix > 0 && would == 0 && sRlfTomb > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "rolelotpick force (switch " + (on == true ? "on" : "off") + "): " + sRlfFacts + "; deltas would 49010=" + would + ", fixed 49011=" + fix + ", errors 49012=" + err + "; verdict: " + v;
            sRlfAfter = null;
            return res;
        }
    }
}
