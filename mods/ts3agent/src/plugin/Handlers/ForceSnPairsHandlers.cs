using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6902 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   pairjigspot_force:    an NPC stands where one Sim fits and a pair does not (setup searches such a spot); another one gives it a
    //                         Simoleon. Judged by the counters: they rise only when the pair needs another place.
    //   bonechatend_force:    a household Sim chats with an NPC marked as Bonehilda, whose half is cancelled at once. Judged by the counters
    //                         (would = the chat was played without her).
    //   conventionflag_force: a test copy of the fortune teller job says "hosting" while its Sim does not. BROKEN = the flag stays.
    public static partial class Handlers
    {
        static readonly string[] kFspSwitch = { "pairjigspot", "bonechatend", "conventionflag" };
        const int kFspFirst = 58060;  // would / fixed / errors, three slots a switch
        const BindingFlags kFspAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceSnPairs()
        {
            Dispatcher.Register("pairjigspot_force", delegate (Args a) { return ForceFsp(a, 0); });
            Dispatcher.Register("bonechatend_force", delegate (Args a) { return ForceFsp(a, 1); });
            Dispatcher.Register("conventionflag_force", delegate (Args a) { return ForceFsp(a, 2); });
        }

        static Sim sFspA, sFspB;
        static bool sFspBone, sFspCut;
        static Vector3 sFspHome;
        static FortuneTellerCareer sFspJob;
        static int[] sFspBase;

        static Sim FspPick(bool household, Sim near)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != near && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable == household && s.Service == null
                    && s.SimDescription.AssignedRole == null && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.SimInRabbitHolePosture && !s.IsSleeping && s.Posture != null && s.Posture.AllowsNormalSocials()) return s;
            return null;
        }

        // A spot and a heading where EA's search for one Sim keeps the place and the search for the pair jig has to move at least 30 cm.
        static bool FspTightSpot(Sim target)
        {
            SocialJigTwoPerson jig = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            if (jig == null) return false;
            try
            {
                Lot lot = Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null ? Household.ActiveHousehold.LotHome : target.LotCurrent;
                for (int i = 0; i < 400; i++)
                {
                    Vector3 p = lot.GetRandomPosition(true, false);
                    if (p == Vector3.Invalid) continue;
                    Vector3 f = RandomUtil.GetRandomDirXZ(), p1 = p, f1 = f;
                    if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(target, ref p1, ref f1)) continue;
                    Vector3 p2 = p1, f2 = f1;
                    if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(jig, ref p2, ref f2) || (p2 - p1).LengthSqr() < 0.09f) continue;
                    target.SetPosition(p1);
                    target.SetForward(f1);
                    return true;
                }
                return false;
            }
            finally { jig.Destroy(); }
        }

        static object ForceFsp(Args a, int part)
        {
            RequireLive();
            string sw = kFspSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFspBase != null; FspUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFspFirst + 3 * kFspSwitch.Length) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FspUndo();
                sFspA = FspPick(part == 1, null);
                if (part < 2) sFspB = FspPick(false, sFspA);
                if (sFspA == null || (part < 2 && sFspB == null)) { sFspA = null; throw new McpException(sw + "_force: not enough free adults on a lot"); }
                sFspBase = (int[])c.Clone();
                try
                {
                    if (part == 0)
                    {
                        sFspHome = sFspB.Position;
                        sFspA.InteractionQueue.CancelAllInteractions(); sFspB.InteractionQueue.CancelAllInteractions();
                        if (!FspTightSpot(sFspB)) throw new McpException("pairjigspot_force: no spot on the home lot where a Sim fits and a pair does not");
                    }
                    else if (part == 1)
                    {
                        sFspA.InteractionQueue.CancelAllInteractions(); sFspB.InteractionQueue.CancelAllInteractions();
                        sFspB.SimDescription.IsBonehilda = true; sFspBone = true;
                    }
                    else
                    {
                        FortuneTellerCareer st = CareerManager.GetStaticOccupation(OccupationNames.FortuneTeller) as FortuneTellerCareer;
                        if (st == null) throw new McpException("conventionflag_force: no fortune teller career in this install");
                        sFspJob = st.Clone() as FortuneTellerCareer;
                        sFspJob.OwnerDescription = sFspA.SimDescription;
                        sFspJob.IsHostingConvention = true;
                    }
                }
                catch (Exception) { FspUndo(); throw; }
                r["sim"] = sFspA.FullName; r["sim2"] = sFspB != null ? sFspB.FullName : null;
                return r;
            }
            if (sFspA == null || sFspBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFspBase = (int[])c.Clone();
                InteractionPriority user = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                if (part == 0)
                {
                    Type give = typeof(Sim).GetNestedType("GiveAwaySimoleons", kFspAll).GetNestedType("Definition", kFspAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(give, kFspAll, null, new object[] { "test", 1, null }, null);
                    r["queued"] = sFspA.InteractionQueue.AddNext(d.CreateInstance(sFspB, sFspA, user, false, true));
                }
                else if (part == 1)
                {
                    r["queued"] = sFspA.InteractionQueue.AddNext(BonehildaCoffin.ChatWithBonehilda.Singleton.CreateInstance(sFspB, sFspA, user, false, true));
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FspCutHerHalf));
                }
                else
                    try { sFspJob.IsMissingWork(); }
                    catch (NullReferenceException) { }  // the copy has no work place: EA's base test after the flag can fail on it
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int ws = kFspFirst + part * 3;
            int would = c[ws] - sFspBase[ws], fixd = c[ws + 1] - sFspBase[ws + 1], err = c[ws + 2] - sFspBase[ws + 2];
            bool broken, ok;
            string detail;
            if (part == 0) { broken = would > 0; ok = fixd > 0; detail = "pair place tested " + (would + fixd > 0) + ", moved to one that fits " + ok; }
            else if (part == 1) { broken = sFspCut && would > 0; ok = sFspCut && fixd > 0; detail = "her half cancelled " + sFspCut + ", chat played without her " + (would > 0); }
            else { broken = sFspJob.IsHostingConvention; ok = !broken; detail = "hosting flag after the work test " + broken; }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Cancels Bonehilda's half as soon as the player's Sim has queued it (at most about 60 real seconds).
        static void FspCutHerHalf()
        {
            FieldInfo h = typeof(BonehildaCoffin.ChatWithBonehilda).GetField("mBonehildaInstance", kFspAll);
            for (int i = 0; i < 1800; i++)
            {
                Simulator.Sleep(0u);
                if (sFspA == null || sFspA.HasBeenDestroyed || sFspB == null) return;
                BonehildaCoffin.ChatWithBonehilda now = sFspA.CurrentInteraction as BonehildaCoffin.ChatWithBonehilda;
                InteractionInstance half = now != null ? h.GetValue(now) as InteractionInstance : null;
                if (half == null || !now.RouteComplete) continue;
                if (((BonehildaCoffin.ChatWithBonehilda)half).RouteComplete) return;  // she was faster: no case
                sFspCut = true;
                sFspB.InteractionQueue.CancelInteraction(half.Id, ExitReason.CanceledByScript);
                return;
            }
        }

        static void FspUndo()
        {
            if (sFspA != null && !sFspA.HasBeenDestroyed && sFspB != null) sFspA.InteractionQueue.CancelAllInteractions();
            if (sFspB != null && !sFspB.HasBeenDestroyed)
            {
                sFspB.InteractionQueue.CancelAllInteractions();
                if (sFspBone) sFspB.SimDescription.IsBonehilda = false;
                if (sFspHome != Vector3.Zero) sFspB.SetPosition(sFspHome);
            }
            sFspA = null; sFspB = null; sFspBone = false; sFspCut = false; sFspHome = Vector3.Zero; sFspJob = null; sFspBase = null;
        }
    }
}
