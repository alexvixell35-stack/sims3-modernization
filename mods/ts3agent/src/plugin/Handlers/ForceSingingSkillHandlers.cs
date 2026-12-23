using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12325. karaokeskill_force and duetskill_force: ops setup|trigger|read|undo, duetskill_force also cancel;
    // read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger.
    // singcheat_force: ops run|undo, no switch: what EA's cheat order does, then the singer career. Test Sims are NPCs, the orders are EA's.
    public static partial class Handlers
    {
        static void RegisterForceSingingSkill()
        {
            Dispatcher.Register("karaokeskill_force", delegate (Args a) { return FsnkRun(a, 0); });
            Dispatcher.Register("duetskill_force", delegate (Args a) { return FsnkRun(a, 1); });
            Dispatcher.Register("singcheat_force", delegate (Args a) { return FsnkCheat(a); });
        }

        static readonly string[] kFsnkSwitch = { "karaokeskill", "duetskill" };
        static readonly int[] kFsnkWould = { 117026, 117029 };
        const BindingFlags kFsnkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsnkBase;
        static bool sFsnkSet;
        static readonly Sim[] sFsnkSims = new Sim[2];      // solo: without a job, with the singer career; duet: the two singers
        static readonly float[] sFsnkFrom = new float[2];  // singing points at trigger, -1 = no skill
        static Sim sFsnkSinger;                            // got the singer career for the test
        static readonly List<GameObject> sFsnkMade = new List<GameObject>();

        // An idle adult human NPC on a lot, without a job and without the singing skill; his actions are cancelled.
        static Sim FsnkPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsEP11Bot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null
                    && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && s.Occupation == null && !s.SkillManager.HasElement(SkillNames.Entertainer))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC without a job on a lot");
        }

        static KaraokeMachine FsnkMachine(Sim near)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("karaoke") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!(o is KaraokeMachine)) { o.Destroy(); continue; }
                sFsnkMade.Add(o);
                World.FindGoodLocationParams at = new World.FindGoodLocationParams(near.Position);
                if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("no room for the karaoke machine near the test Sim");
                return (KaraokeMachine)o;
            }
            throw new McpException("no karaoke machine in the catalogue (Showtime missing?)");
        }

        static void FsnkCareer(Sim s)
        {
            AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.SingerCareer, false, true);
            p.CharacterImportRequest = false;
            if (!s.AcquireOccupation(p) || !(s.Occupation is SingerCareer)) throw new McpException("the test Sim did not get the singer career");
            sFsnkSinger = s;
        }

        static float FsnkPoints(Sim s) { Skill k = s.SkillManager.GetElement(SkillNames.Entertainer); return k == null ? -1f : k.SkillPoints; }
        static float FsnkGain(Sim s) { Skill k = s.SkillManager.GetElement(SkillNames.Entertainer); return k == null ? 0f : k.SkillGainRate; }
        static string FsnkText(float v) { return v < 0f ? "no skill" : v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        static bool FsnkSings(Sim s)
        {
            InteractionInstance i = s.CurrentInteraction;
            return i != null && i.Target is KaraokeMachine && (i is KaraokeMachine.Sing || i.GetType().Name == "SingAlone" || i.GetType().Name == "SingWith");
        }

        // EA's own order at a machine placed for the test.
        static void FsnkOrder(string order, Sim actor, Sim with)
        {
            Type t = typeof(KaraokeMachine).GetNestedType(order, kFsnkAll);
            InteractionDefinition d = t.GetField("Singleton", kFsnkAll).GetValue(null) as InteractionDefinition;
            InteractionInstance i = d.CreateInstance(FsnkMachine(actor), actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (with != null)
            {
                List<object> pick = new List<object>();
                pick.Add(with);
                typeof(InteractionInstance).GetField("mSelectedObjects", kFsnkAll).SetValue(i, pick);
            }
            if (!actor.InteractionQueue.Add(i)) throw new McpException("the order " + order + " was not taken into the queue");
        }

        static object FsnkRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsnkSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsnkSet; FsnkUndo(); return r; }
            if (op == "setup")
            {
                FsnkUndo();
                sFsnkSet = true;
                sFsnkSims[0] = FsnkPick(null);
                sFsnkSims[1] = FsnkPick(sFsnkSims[0]);
                if (part == 0) FsnkCareer(sFsnkSims[1]);
                return r;
            }
            if (!sFsnkSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Sim one = sFsnkSims[0], two = sFsnkSims[1];
            if (op == "trigger")
            {
                sFsnkBase = (int[])c.Clone();
                for (int k = 0; k < 2; k++) sFsnkFrom[k] = FsnkPoints(sFsnkSims[k]);
                if (part == 0) { FsnkOrder("SingAlone", one, null); FsnkOrder("SingAlone", two, null); }
                else FsnkOrder("SingWith", one, two);
                return r;
            }
            if (sFsnkBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "cancel" && part == 1)
            {
                // the steps ask again until both really gain; then the one who asked drops out in the middle of the song
                r["singing"] = FsnkPoints(one) > 0f && FsnkPoints(two) > 0f && FsnkGain(one) > 0f && FsnkGain(two) > 0f && FsnkSings(one) && FsnkSings(two);
                if (true.Equals(r["singing"])) one.InteractionQueue.CancelAllInteractions();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part == 1 ? "|cancel" : ""));
            if (FsnkSings(one) || FsnkSings(two)) throw new McpException("the test Sims still sing (no verdict yet)");
            int ws = kFsnkWould[part];
            int would = c[ws] - sFsnkBase[ws], fixd = c[ws + 1] - sFsnkBase[ws + 1], err = c[ws + 2] - sFsnkBase[ws + 2];
            float p1 = FsnkPoints(one), p2 = FsnkPoints(two);
            bool up1 = p1 > Math.Max(0f, sFsnkFrom[0]), up2 = p2 > Math.Max(0f, sFsnkFrom[1]), still = FsnkGain(one) == 0f && FsnkGain(two) == 0f;
            // solo: the Sim with the career gains either way (control); duet: both gain or neither
            bool broken = !up1 && p1 < 0f && (part == 0 ? up2 : !up2 && p2 < 0f), good = up1 && up2;
            bool? on = ModOn(sw);
            string verdict = err > 0 || !still ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && good ? "FIXED" : "NOBUG";
            string who = part == 0 ? "without the career " : "first singer ", who2 = part == 0 ? ", with the singer career " : ", second singer ";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): singing points before and after: " + who + FsnkText(sFsnkFrom[0]) + " > " + FsnkText(p1) + who2 + FsnkText(sFsnkFrom[1]) + " > " + FsnkText(p2)
                + "; gain stopped=" + still + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // The steps of DEBUG_AddSkillOrSetLevel.Run for level 3, without its dialog, then the singer career, then the job is left again.
        static object FsnkCheat(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "run");
            if (op == "undo") { r["undone"] = sFsnkSet; FsnkUndo(); return r; }
            if (op != "run") throw new McpException("singcheat_force: op run|undo");
            FsnkUndo();
            sFsnkSet = true;
            Sim s = sFsnkSims[0] = FsnkPick(null);
            Skill k = s.SkillManager.AddElement(SkillNames.Entertainer);
            if (k == null) throw new McpException("AddElement gave no singing skill");
            int goal = Math.Min(3, k.MaxSkillLevel);
            for (int i = k.SkillLevel; i < goal; i++)
            {
                k.ForceGainPointsForLevelUp();
                if (k.GatedFromLevelingUp) k.ForceLevelUpRequirementsComplete();
            }
            int set = s.SkillManager.GetSkillLevel(SkillNames.Entertainer);
            string name = k.Name;
            bool shown = k.IsVisibleInUI();
            FsnkCareer(s);
            int joined = s.SkillManager.GetSkillLevel(SkillNames.Entertainer);
            s.Occupation.LeaveJob(false, Career.LeaveJobReason.kDebug);
            int left = s.SkillManager.GetSkillLevel(SkillNames.Entertainer);
            r["line"] = "singcheat: level after the cheat " + set + ", in the singer career " + joined + ", after leaving it " + left + "; name in the list '" + name + "', in the skill panel=" + shown
                + "; verdict: " + (set == 3 && joined == 3 && left == 3 ? "KEPT" : "LOST");
            return r;
        }

        static void FsnkUndo()
        {
            foreach (Sim s in sFsnkSims) if (s != null && !s.HasBeenDestroyed && sFsnkMade.Count > 0) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFsnkMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsnkMade.Clear();
            if (sFsnkSinger != null && !sFsnkSinger.HasBeenDestroyed && sFsnkSinger.Occupation is SingerCareer) sFsnkSinger.Occupation.LeaveJob(false, Career.LeaveJobReason.kDebug);
            sFsnkSinger = null;
            // the picked Sims had no singing skill before the test
            foreach (Sim s in sFsnkSims) if (s != null && !s.HasBeenDestroyed && s.SkillManager.HasElement(SkillNames.Entertainer)) s.SkillManager.RemoveElement(SkillNames.Entertainer);
            sFsnkSims[0] = sFsnkSims[1] = null;
            sFsnkSet = false; sFsnkBase = null;
        }
    }
}
