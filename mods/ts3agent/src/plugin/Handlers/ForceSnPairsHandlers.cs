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
    //   pairjigspot_force:    two NPCs stand still (op ready), then trigger puts one where a Sim fits and a pair does not, the other near him,
    //                         and orders "give a Simoleon" in the same call. BROKEN = the pair does not fit where EA's jig stands.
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
        static Vector3 sFspHome, sFspHomeA;
        static Vector3[] sFspSpot;            // place and heading of the target, then of the giver: kept from arm to arm
        static ulong sFspLastA, sFspLastB;    // the pair of the arm before
        static bool sFspSame, sFspReady, sFspStill, sFspFits;
        static float sFspOff;
        static string sFspEnd;
        static InteractionInstance sFspUp;
        static FortuneTellerCareer sFspJob;
        static int[] sFspBase;

        static Sim FspPick(bool household, Sim near)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != near && FspGood(s, household)) return s;
            return null;
        }

        static bool FspGood(Sim s, bool household)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable == household && s.Service == null
                    && s.SimDescription.AssignedRole == null && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.SimInRabbitHolePosture && !s.IsSleeping && s.Posture != null && s.Posture.AllowsNormalSocials();
        }

        // Is there a better place for the pair jig than this one, at least 30 cm away? EA's search, as the fix asks it.
        static bool FspPairMoves(SocialJigTwoPerson jig, Vector3 at, Vector3 face, ref Vector3 to)
        {
            to = at;
            Vector3 f = face;
            return Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(jig, ref to, ref f) && (to - at).LengthSqr() >= 0.09f;
        }

        // Puts both Sims there and asks EA's searches again as they stand: one Sim keeps the place, the pair has to move.
        static bool FspPlacePair(SocialJigTwoPerson jig, Vector3 spot, Vector3 face, Vector3 giver, Vector3 giverFace)
        {
            sFspB.SetPosition(spot); sFspB.SetForward(face);
            sFspA.SetPosition(giver); sFspA.SetForward(giverFace);
            Vector3 p = sFspB.Position, f = sFspB.ForwardVector, to = p;
            return Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sFspB, ref p, ref f) && (p - spot).LengthSqr() < 0.0025f && FspPairMoves(jig, p, f, ref to);
        }

        // A spot and a heading where EA's search for one Sim keeps the place and the search for the pair jig has to move at least 30 cm; the
        // giver stands near it in the same room. The place of the arm before is used again when it still is such a spot. Beside furniture
        // first: an open lot has no such spot at random places (forced run of 2026-12-22). The household's lot first: it is in full detail.
        static string FspTightSpot()
        {
            SocialJigTwoPerson jig = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            if (jig == null) return "EA's pair jig could not be created (" + Simulator.sCreateObjectError + ")";
            int asked = 0, noSim = 0, noPair = 0, noGiver = 0, notNow = 0;
            try
            {
                if (sFspSpot != null && FspPlacePair(jig, sFspSpot[0], sFspSpot[1], sFspSpot[2], sFspSpot[3])) { sFspSame = true; return null; }
                sFspSame = false;
                List<Lot> lots = new List<Lot>();
                foreach (Lot l in new Lot[] { Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null, sFspA.LotCurrent, sFspB.LotCurrent })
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
                        Vector3 f1 = RandomUtil.GetRandomDirXZ(), p1 = p, to = p;
                        if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sFspB, ref p1, ref f1) || TombRoomManager.IsPointInAFoggedRoom(p1)) { noSim++; continue; }
                        if (!FspPairMoves(jig, p1, f1, ref to)) { noPair++; continue; }
                        sFspB.SetPosition(p1); sFspB.SetForward(f1);
                        Vector3 g = p1 + f1 * 2f, gf = f1;
                        if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sFspA, ref g, ref gf)) { noGiver++; continue; }
                        sFspA.SetPosition(g); sFspA.SetForward(gf);
                        if (sFspA.RoomId != sFspB.RoomId || sFspA.Level != sFspB.Level || sFspA.LotCurrent != sFspB.LotCurrent) { noGiver++; continue; }
                        if (!FspPlacePair(jig, p1, f1, g, gf)) { notNow++; continue; }
                        sFspSpot = new Vector3[] { p1, f1, g, gf };
                        return null;
                    }
                }
                return "no spot where a Sim fits and a pair has to move (" + lots.Count + " lots, " + asked + " places: no room for the Sim " + noSim + ", no better place for a pair " + noPair + ", no room for the giver " + noGiver + ", not with both there " + notNow + ")";
            }
            finally { jig.Destroy(); }
        }

        // Follows the order until EA's jig stands and the giver walks (at most about 90 real seconds), then asks EA's own
        // test whether the pair fits where the jig stands, in its heading.
        static void FspWatchJig()
        {
            Type give = typeof(Sim).GetNestedType("GiveAwaySimoleons", kFspAll);
            FieldInfo h = give.GetField("mJig", kFspAll);
            int seen = 0;
            for (int i = 0; i < 2700; i++)
            {
                Simulator.Sleep(0u);
                if (sFspA == null || sFspA.HasBeenDestroyed || sFspB == null) return;
                InteractionInstance now = sFspA.CurrentInteraction;
                SocialJigTwoPerson jig = now != null && now.GetType() == give ? h.GetValue(now) as SocialJigTwoPerson : null;
                if (now == null || now.GetType() != give) { if (sFspSeen) { sFspEnd = seen > 0 ? "" : "the order ended before the jig was seen"; return; } continue; }
                sFspSeen = true;
                if (jig == null || jig.HasBeenDestroyed || !jig.InWorld) continue;
                Vector3 p = jig.Position, f = jig.ForwardVector;
                sFspFits = Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(jig, ref p, ref f, Sims3.Gameplay.GlobalFunctions.FindGoodLocationStrategies.SamePosition, false) && f * jig.ForwardVector > 0.99f;
                sFspOff = (jig.Position - sFspSpot[0]).Length();
                if (++seen < 90 && !sFspA.IsRouting) continue;  // the last look counts: the fix acts when the route is asked for, before he walks
                sFspEnd = "";
                return;
            }
            sFspEnd = "the order did not start";
        }

        static void FspQuiet(Sim s, bool on)
        {
            if (s == null || s.HasBeenDestroyed || s.Autonomy == null) return;
            if (on) s.Autonomy.IncrementAutonomyDisabled(); else s.Autonomy.DecrementAutonomyDisabled();
        }

        static bool FspIdle(Sim s)
        {
            if (s.Posture == s.Standing && s.CurrentInteraction == null && !s.IsRouting) return true;
            if (sFspUp != null && s.InteractionQueue.HasInteraction(sFspUp)) return false;
            s.InteractionQueue.CancelAllInteractions();
            if (s.Posture != s.Standing) { sFspUp = s.Posture.GetStandingTransition(); if (sFspUp != null) s.InteractionQueue.AddNext(sFspUp); }
            return false;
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
                if (part == 0 && sFspLastA != 0uL)
                {
                    // both arms with the same two Sims, when they still can
                    SimDescription da = SimDescription.Find(sFspLastA), db = SimDescription.Find(sFspLastB);
                    if (da != null && db != null && FspGood(da.CreatedSim, false) && FspGood(db.CreatedSim, false)) { sFspA = da.CreatedSim; sFspB = db.CreatedSim; }
                }
                if (sFspA == null) { sFspA = FspPick(part == 1, null); if (part < 2) sFspB = FspPick(false, sFspA); }
                if (sFspA == null || (part < 2 && sFspB == null)) { sFspA = null; throw new McpException(sw + "_force: not enough free adults on a lot"); }
                sFspBase = (int[])c.Clone();
                try
                {
                    if (part == 0)
                    {
                        sFspLastA = sFspA.SimDescription.SimDescriptionId; sFspLastB = sFspB.SimDescription.SimDescriptionId;
                        sFspHome = sFspB.Position; sFspHomeA = sFspA.Position;
                        FspQuiet(sFspA, true); FspQuiet(sFspB, true); sFspStill = true;  // nothing of their own until undo: they would leave the spot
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
            if (op == "ready")
            {
                if (part != 0) throw new McpException(sw + "_force: op ready is for pairjigspot only");
                bool a1 = FspIdle(sFspA), b1 = a1 && FspIdle(sFspB);  // one after the other: they share the stand-up order's field
                sFspReady = a1 && b1;
                r["ready"] = sFspReady; r["giver"] = FspDoes(sFspA); r["target"] = FspDoes(sFspB);
                return r;
            }
            if (op == "watched") { r["done"] = sFspEnd != null; r["giver"] = FspDoes(sFspA); return r; }
            if (op == "trigger")
            {
                if (part == 0)
                {
                    if (!sFspReady || !FspIdle(sFspA) || !FspIdle(sFspB)) throw new McpException("pairjigspot_force: setup: poll op ready first (" + FspDoes(sFspA) + "; " + FspDoes(sFspB) + ")");
                    string no = FspTightSpot();  // in the same call as the order: nobody can walk off in between
                    if (no != null) throw new McpException("pairjigspot_force: setup: " + no);
                    r["same_spot"] = sFspSame;
                }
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
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FspWatchJig));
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
            if (part == 0)
            {
                if (sFspEnd != "") throw new McpException("pairjigspot_force: setup: " + (sFspEnd ?? "still waiting for the jig") + " (" + FspDoes(sFspA) + "; " + FspDoes(sFspB) + ")");
                broken = !sFspFits; ok = sFspFits;
                detail = "jig " + sFspOff.ToString("0.00") + " m from the target, the pair fits there " + sFspFits + ", same spot as the arm before " + sFspSame;
            }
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

        static string FspDoes(Sim s)
        {
            return s.FullName + ": " + (s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "nothing") + ", posture " + s.Posture;
        }

        static void FspUndo()
        {
            if (sFspStill)
            {
                FspQuiet(sFspA, false); FspQuiet(sFspB, false);
                if (sFspA != null && !sFspA.HasBeenDestroyed) { sFspA.InteractionQueue.CancelAllInteractions(); if (sFspHomeA != Vector3.Zero) sFspA.SetPosition(sFspHomeA); }
            }
            sFspStill = false; sFspReady = false; sFspFits = false; sFspSame = false; sFspOff = 0f; sFspEnd = null; sFspUp = null; sFspHomeA = Vector3.Zero;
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
