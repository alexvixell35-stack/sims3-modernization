using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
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
        static bool sFspBuff, sFspBone, sFspCut, sFspSeen, sFspFast;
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
        // Beside furniture first: an open lot has no such spot at random places (forced run of 2026-12-22). The first Sim's lot first: only a short walk.
        static string FspTightSpot(Sim first, Sim target)
        {
            SocialJigTwoPerson jig = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            if (jig == null) return "EA's pair jig could not be created (" + Simulator.sCreateObjectError + ")";
            int asked = 0, noSim = 0, noPair = 0, same = 0;
            try
            {
                List<Lot> lots = new List<Lot>();
                foreach (Lot l in new Lot[] { first.LotCurrent, target.LotCurrent, Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null })
                    if (l != null && !l.IsWorldLot && !lots.Contains(l)) lots.Add(l);
                foreach (Lot lot in lots)
                {
                    List<Vector3> from = new List<Vector3>();
                    foreach (GameObject o in lot.GetObjects<GameObject>())
                        if (o != null && o.InWorld && !(o is Sim) && !(o is Lot) && o.Parent == null && from.Count < 300) from.Add(o.Position);
                    for (int i = 0; i < 200; i++) from.Add(lot.GetRandomPosition(true, false));
                    foreach (Vector3 p in from)
                    {
                        if (p == Vector3.Invalid || TombRoomManager.IsPointInAFoggedRoom(p)) continue;
                        asked++;
                        Vector3 f = RandomUtil.GetRandomDirXZ(), p1 = p, f1 = f;
                        if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(target, ref p1, ref f1) || TombRoomManager.IsPointInAFoggedRoom(p1)) { noSim++; continue; }
                        Vector3 p2 = p1, f2 = f1;
                        if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(jig, ref p2, ref f2)) { noPair++; continue; }
                        if ((p2 - p1).LengthSqr() < 0.09f) { same++; continue; }
                        target.SetPosition(p1);
                        target.SetForward(f1);
                        return null;
                    }
                }
                return "no spot where a Sim fits and a pair has to move (" + lots.Count + " lots, " + asked + " places: no room for the Sim " + noSim + ", none for a pair " + noPair + ", both fit " + same + ")";
            }
            finally { jig.Destroy(); }
        }

        // AddNext answers no without a word: ask EA's test first and tell its reason.
        static void FspPush(string sw, Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i))
                throw new McpException(sw + "_force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why + (tip != null ? " (" + tip() + ")" : ""));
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
                        string no = FspTightSpot(sFspA, sFspB);
                        if (no != null) throw new McpException("pairjigspot_force: " + no);
                    }
                    else if (part == 1)
                    {
                        sFspA.InteractionQueue.CancelAllInteractions(); sFspB.InteractionQueue.CancelAllInteractions();
                        if (sFspA.LotCurrent != sFspB.LotCurrent || sFspA.RoomId != sFspB.RoomId)
                        {
                            // from another lot or room the walk alone outlasts the step
                            if (sFspA.Posture != sFspA.Standing) throw new McpException("bonechatend_force: " + sFspA.FullName + " is far from " + sFspB.FullName + " and not standing (posture " + sFspA.Posture + ")");
                            Vector3 at = sFspB.Position, face = Vector3.UnitZ;
                            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sFspA, ref at, ref face)) throw new McpException("bonechatend_force: no free spot beside " + sFspB.FullName);
                            sFspA.SetPosition(at); sFspA.SetForward(face);
                        }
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
                    // EA's tuning offers Give Simoleons only to a Sim with this moodlet (Into the Future)
                    if (!sFspA.BuffManager.HasElement(BuffNames.HonoredPhilanthropist))
                    {
                        sFspBuff = sFspA.BuffManager.AddElement(BuffNames.HonoredPhilanthropist, Origin.FromTimeStatue);
                        if (!sFspA.BuffManager.HasElement(BuffNames.HonoredPhilanthropist)) throw new McpException("pairjigspot_force: setup: " + sFspA.FullName + " did not get the moodlet EA asks for (Into the Future not installed?)");
                    }
                    Type give = typeof(Sim).GetNestedType("GiveAwaySimoleons", kFspAll).GetNestedType("Definition", kFspAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(give, kFspAll, null, new object[] { "test", 1, null }, null);
                    FspPush("pairjigspot", sFspA, d.CreateInstance(sFspB, sFspA, user, false, true));
                }
                else if (part == 1)
                {
                    FspPush("bonechatend", sFspA, BonehildaCoffin.ChatWithBonehilda.Singleton.CreateInstance(sFspB, sFspA, user, false, true));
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
            else if (part == 1) { broken = sFspCut && would > 0; ok = sFspCut && fixd > 0; detail = "her half cancelled " + sFspCut + (sFspCut ? "" : sFspFast ? " (she arrived in the same tick)" : sFspSeen ? " (the chat ended before he reached her)" : " (his chat never ran)") + ", chat played without her " + (would > 0); }
            else { broken = sFspJob.IsHostingConvention; ok = !broken; detail = "hosting flag after the work test " + broken; }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Cancels Bonehilda's half once the player's Sim has arrived and waits for her (at most about 60 real seconds). She always stands
        // nearer to her side of the jig than he does to his, so until then her arrival is taken back: she counts as still on her way.
        static void FspCutHerHalf()
        {
            FieldInfo h = typeof(BonehildaCoffin.ChatWithBonehilda).GetField("mBonehildaInstance", kFspAll);
            for (int i = 0; i < 1800; i++)
            {
                Simulator.Sleep(0u);
                if (sFspA == null || sFspA.HasBeenDestroyed || sFspB == null) return;
                BonehildaCoffin.ChatWithBonehilda now = sFspA.CurrentInteraction as BonehildaCoffin.ChatWithBonehilda;
                InteractionInstance half = now != null ? h.GetValue(now) as InteractionInstance : null;
                if (now != null) sFspSeen = true;
                if (half == null) continue;
                if (!now.RouteComplete) { ((BonehildaCoffin.ChatWithBonehilda)half).RouteComplete = false; continue; }
                if (((BonehildaCoffin.ChatWithBonehilda)half).RouteComplete) { sFspFast = true; return; }  // both in the same tick: no case, run it again
                sFspCut = true;
                sFspB.InteractionQueue.CancelInteraction(half.Id, ExitReason.CanceledByScript);
                return;
            }
        }

        static void FspUndo()
        {
            if (sFspA != null && !sFspA.HasBeenDestroyed && sFspB != null) sFspA.InteractionQueue.CancelAllInteractions();
            if (sFspBuff && sFspA != null && !sFspA.HasBeenDestroyed) sFspA.BuffManager.RemoveElement(BuffNames.HonoredPhilanthropist);
            if (sFspB != null && !sFspB.HasBeenDestroyed)
            {
                sFspB.InteractionQueue.CancelAllInteractions();
                if (sFspBone) sFspB.SimDescription.IsBonehilda = false;
                if (sFspHome != Vector3.Zero) sFspB.SetPosition(sFspHome);
            }
            sFspA = null; sFspB = null; sFspBuff = false; sFspBone = false; sFspCut = false; sFspSeen = false; sFspFast = false; sFspHome = Vector3.Zero; sFspJob = null; sFspBase = null;
        }
    }
}
