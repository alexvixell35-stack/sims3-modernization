using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of the four chance-scale fixes (MathScan.cs, docs/2028, PR 1103). One step per switch, `<sw>_force`, args
    // {op: "setup"|"trigger"|"read"|"undo"}. Each drives EA's own (hooked) method and "read" returns
    // "line" = "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" plus the counter deltas of the trigger.
    //   consignfeedbackscale  EA's ConsignmentRegister.OnDailyAlarm, called directly with its consigned-object and attempt
    //                         tables swapped for empty ones for the call (nothing is sold, returned or decremented). The fix
    //                         acts per alarm; BROKEN = the alarm ran with the 0-1 chances, FIXED = with the percent values
    //                         and the tunables back to EA's after it.
    //   hecklefailscale       a detached SingerCareer owned by an NPC, FeelingHeckled set; a SingAGram instance sits at the
    //                         head of the NPC's queue for the one getter read (removed right after, no yield in between).
    //                         BROKEN = ChanceOfHeckleFail is the 0-1 value, FIXED = the value x100.
    //   ufogemweights         a CarUFO.TravelTo instance with the selected Sim as actor (an NPC's inventory destroys every
    //                         added object: Inventory.AddInternal testPurge); the Moon reward weights are set to Gem only
    //                         for the step; EA's private GiveReward x20, each gem taken from the inventory and destroyed.
    //                         BROKEN = no gem from the last 5 of the 10, FIXED = some.
    //   horsethoughtballoon   EA's Sim.FeedHarvestable.StartFeedHarvestable x40 with an NPC target (a horse when the world
    //                         has one; the roll does not look at the species), a probe harvestable that counts the
    //                         thumbnail reads (one per passed roll; its key is invalid, so no balloon shows) and a detached
    //                         StateMachineClient. BROKEN = 40/40 passed, FIXED = some failed.
    public static partial class Handlers
    {
        static void RegisterForceMathScan()
        {
            Dispatcher.Register("consignfeedbackscale_force", delegate(Args a) { return ForceMathScan("consignfeedbackscale", a); });
            Dispatcher.Register("hecklefailscale_force", delegate(Args a) { return ForceMathScan("hecklefailscale", a); });
            Dispatcher.Register("ufogemweights_force", delegate(Args a) { return ForceMathScan("ufogemweights", a); });
            Dispatcher.Register("horsethoughtballoon_force", delegate(Args a) { return ForceMathScan("horsethoughtballoon", a); });
        }

        static readonly string[] kMsfNames = { "consignfeedbackscale", "hecklefailscale", "ufogemweights", "horsethoughtballoon" };
        const int kMsfErr = 22520, kMsfFirst = 22521, kMsfRolls = 40, kMsfUfoRolls = 20;  // UFO: 20 rolls, one gem TNS each for the selected Sim; fixed = 22521 + 2i, would = 22522 + 2i (MathScan.cs)
        const BindingFlags kMsfAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        static string sMsfSw;
        static Sim sMsfSim, sMsfSim2;
        static int[] sMsfBase, sMsfAfter;
        static string sMsfFacts, sMsfVerdict;

        // Counts the thumbnail reads EA makes when the balloon roll passes; made uninitialized, never put in the world.
        sealed class MsfFeedProbe : GameObject
        {
            public int Reads;
            public override ThumbnailKey GetThumbnailKey() { Reads++; return ThumbnailKey.kInvalidThumbnailKey; }
        }

        static int[] MsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22528) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without MathScan.cs's counters)");
            return c;
        }

        static FieldInfo MsfField(Type t, string name)
        {
            FieldInfo f = t == null ? null : t.GetField(name, kMsfAll);
            if (f == null) throw new McpException("mathscan force: " + (t == null ? "?" : t.Name) + "." + name + " not found");
            return f;
        }

        static bool MsfFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.InteractionQueue != null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        // An NPC (not selectable, not the active household): a horse first when horse is true, else a human teen or older.
        static Sim MsfNpc(bool horse, Sim not)
        {
            Sim human = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!MsfFree(s) || s == not) continue;
                if (horse && s.IsHorse) return s;
                if (human == null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove && s.Inventory != null) human = s;
            }
            return human;
        }

        static object ForceMathScan(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int idx = Array.IndexOf(kMsfNames, sw), slotFixed = kMsfFirst + 2 * idx, slotWould = slotFixed + 1;
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sMsfSw; sMsfSw = null; sMsfSim = null; sMsfSim2 = null; return r; }
            if (op == "setup")
            {
                sMsfSw = sw; sMsfAfter = null; sMsfFacts = null; sMsfVerdict = null; sMsfSim = null; sMsfSim2 = null;
                if (sw == "ufogemweights")
                {
                    // the selected Sim: EA's Inventory.AddInternal destroys whatever TryToAdd puts in an NPC's inventory
                    // (testPurge), so an NPC actor never keeps a reward to read
                    Sim sel = PlumbBob.SelectedActor;
                    if (sel == null || !sel.SimDescription.IsHuman || !sel.SimDescription.TeenOrAbove || sel.Inventory == null)
                        throw new McpException(sw + "_force: needs a selected human teen or older");
                    sMsfSim = sel;
                    r["sim"] = sel.FullName;
                }
                else if (sw == "hecklefailscale")
                {
                    sMsfSim = MsfNpc(false, null);
                    if (sMsfSim == null) throw new McpException(sw + "_force: no NPC teen or older in the world");
                    r["sim"] = sMsfSim.FullName;
                }
                else if (sw == "horsethoughtballoon")
                {
                    sMsfSim2 = MsfNpc(true, null);
                    sMsfSim = MsfNpc(false, sMsfSim2);
                    if (sMsfSim == null || sMsfSim2 == null) throw new McpException(sw + "_force: needs two NPCs in the world");
                    if (sMsfSim2.ThoughtBalloonManager == null) throw new McpException(sw + "_force: " + sMsfSim2.FullName + " has no ThoughtBalloonManager");
                    r["actor"] = sMsfSim.FullName; r["target"] = sMsfSim2.FullName; r["target_horse"] = sMsfSim2.IsHorse;
                }
                sMsfBase = (int[])MsfCounters().Clone();
                return r;
            }
            if (sMsfSw != sw || sMsfBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                if (sw != "consignfeedbackscale" && (sMsfSim == null || sMsfSim.HasBeenDestroyed)) throw new McpException(sw + "_force: the setup Sim is gone");
                sMsfBase = (int[])MsfCounters().Clone();  // deltas of this trigger only
                if (sw == "consignfeedbackscale") MsfConsign();
                else if (sw == "hecklefailscale") MsfHeckle();
                else if (sw == "ufogemweights") MsfUfo();
                else MsfBalloon();
                sMsfAfter = (int[])MsfCounters().Clone();
                r["facts"] = sMsfFacts;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sMsfAfter == null) throw new McpException(sw + "_force: run op trigger before read");
            int would = sMsfAfter[slotWould] - sMsfBase[slotWould], fix = sMsfAfter[slotFixed] - sMsfBase[slotFixed], err = sMsfAfter[kMsfErr] - sMsfBase[kMsfErr];
            string verdict = err > 0 ? "NOBUG" : sMsfVerdict == "BROKEN" && would > 0 && fix == 0 ? "BROKEN" : sMsfVerdict == "FIXED" && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            bool? on = ModOn(sw);
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sMsfFacts + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r[sw + "_would_" + slotWould] = would; r[sw + "_fixed_" + slotFixed] = fix; r["mathscan_errors_" + kMsfErr] = err;
            return r;
        }

        // ---- consignfeedbackscale ----
        static void MsfConsign()
        {
            Type t = typeof(ConsignmentRegister);
            FieldInfo objs = MsfField(t, "sConsignedObjects"), tries = MsfField(t, "sConsignAttempts");
            FieldInfo fMin = MsfField(t, "kQualityMinimumChanceOfPositiveFeedback"), fMax = MsfField(t, "kQualityMaximumChanceOfPositiveFeedback");
            MethodInfo m = t.GetMethod("OnDailyAlarm", kMsfAll, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("consignfeedbackscale_force: ConsignmentRegister.OnDailyAlarm not found");
            float min = (float)fMin.GetValue(null), max = (float)fMax.GetValue(null);
            if (!(max > 0f) || max > 1f) throw new McpException("consignfeedbackscale_force: kQualityMaximumChanceOfPositiveFeedback is " + max + ", not a 0-1 chance (a tuning mod?)");
            object keepObjs = objs.GetValue(null), keepTries = tries.GetValue(null);
            objs.SetValue(null, Activator.CreateInstance(objs.FieldType));
            tries.SetValue(null, Activator.CreateInstance(tries.FieldType));
            try { m.Invoke(null, null); }
            finally { objs.SetValue(null, keepObjs); tries.SetValue(null, keepTries); }
            float min2 = (float)fMin.GetValue(null), max2 = (float)fMax.GetValue(null);
            int[] c = MsfCounters();
            bool acted = c[kMsfFirst] > sMsfBase[kMsfFirst], back = min2 == min && max2 == max;
            sMsfFacts = "EA's ConsignmentRegister.OnDailyAlarm (consignments swapped out for the call): positive feedback chance "
                + min + " to " + max + " on the 0-100 roll, alarm ran with " + (acted ? (min * 100f) + " to " + (max * 100f) + " (percent)" : min + " to " + max + " (" + min + "% to " + max + "%)")
                + ", tunables after " + min2 + "/" + max2;
            sMsfVerdict = !back ? "NOBUG" : acted ? "FIXED" : "BROKEN";
        }

        // ---- hecklefailscale ----
        static void MsfHeckle()
        {
            Sim s = sMsfSim;
            float k = (float)MsfField(typeof(PerformanceCareer), "kChangeOfHeckleFail").GetValue(null);
            if (!(k > 0f) || k > 1f) throw new McpException("hecklefailscale_force: kChangeOfHeckleFail is " + k + ", not a 0-1 chance (a tuning mod?)");
            SingerCareer career = new SingerCareer();
            career.OwnerDescription = s.SimDescription;
            career.FeelingHeckled = true;
            float plain = career.ChanceOfHeckleFail;
            FieldInfo listF = MsfField(typeof(InteractionQueue), "mInteractionList"), activeF = MsfField(typeof(InteractionQueue), "mIsHeadInteractionActive");
            IList list = listF.GetValue(s.InteractionQueue) as IList;
            if (list == null) throw new McpException("hecklefailscale_force: " + s.FullName + " has no interaction list");
            InteractionInstance head = (InteractionInstance)Activator.CreateInstance(typeof(SingerCareer.SingAGram), true);
            head.InstanceActor = s;
            bool wasActive = (bool)activeF.GetValue(s.InteractionQueue);
            float v;
            list.Insert(0, head);
            try
            {
                activeF.SetValue(s.InteractionQueue, true);
                v = career.ChanceOfHeckleFail;
            }
            finally { list.Remove(head); activeF.SetValue(s.InteractionQueue, wasActive); }
            sMsfFacts = s.FullName + " (heckled, detached SingerCareer): ChanceOfHeckleFail " + plain + " with no performance, " + v
                + " with SingAGram at the queue head (EA's kChangeOfHeckleFail " + k + ", added to a 0-100 chance)";
            sMsfVerdict = v == k ? "BROKEN" : Math.Abs(v - k * 100f) < 0.001f ? "FIXED" : "NOBUG";
        }

        // ---- ufogemweights ----
        delegate void MsfVoidFn();  // EA's private TravelTo.GiveReward called like the game calls it, so the swapped hook runs

        static void MsfUfo()
        {
            Sim s = sMsfSim;
            Type travel = typeof(CarUFO).GetNestedType("TravelTo", BindingFlags.NonPublic);
            if (travel == null) throw new McpException("ufogemweights_force: CarUFO.TravelTo not found");
            MethodInfo give = travel.GetMethod("GiveReward", kMsfAll, null, Type.EmptyTypes, null);
            if (give == null) throw new McpException("ufogemweights_force: CarUFO.TravelTo.GiveReward not found");
            FieldInfo moonF = MsfField(typeof(CarUFO), "kTravelToMoonRewardWeights"), locF = MsfField(travel, "mChosenLocation");
            RockGemMetal[] gems = MsfField(typeof(CarUFO), "kTravelToSpaceGemRewardGuids").GetValue(null) as RockGemMetal[];
            float[] moon = moonF.GetValue(null) as float[];
            if (gems == null || gems.Length < 6 || moon == null || moon.Length < 2) throw new McpException("ufogemweights_force: gem list or Moon weights missing");
            gems = (RockGemMetal[])gems.Clone();
            InteractionInstance ii = (InteractionInstance)Activator.CreateInstance(travel, true);
            MsfVoidFn giveFn = (MsfVoidFn)Delegate.CreateDelegate(typeof(MsfVoidFn), ii, give);  // bind-ok: private non-virtual method of TravelTo; MethodInfo.Invoke on the swapped body throws TargetException
            ii.InstanceActor = s;
            FieldInfo actorF = travel.GetField("Actor", BindingFlags.Public | BindingFlags.Instance);
            if (actorF != null) actorF.SetValue(ii, s);
            locF.SetValue(ii, Enum.ToObject(locF.FieldType, 0));  // Moon
            float[] gemOnly = new float[moon.Length];
            gemOnly[1] = 1f;  // [Space Rock, Gem, Metal, Gnome, Cheese]
            int got = 0, late = 0;
            List<string> lateNames = new List<string>();
            moonF.SetValue(null, gemOnly);
            try
            {
                for (int n = 0; n < kMsfUfoRolls; n++)
                {
                    List<ObjectGuid> before = new List<ObjectGuid>();
                    foreach (RockGemMetalBase g in s.Inventory.FindAll<RockGemMetalBase>(false)) before.Add(g.ObjectId);
                    giveFn();
                    foreach (RockGemMetalBase g in s.Inventory.FindAll<RockGemMetalBase>(false))
                    {
                        if (before.Contains(g.ObjectId)) continue;
                        got++;
                        int at = Array.IndexOf(gems, g.Guid);
                        if (at >= 5) { late++; if (!lateNames.Contains(g.Guid.ToString())) lateNames.Add(g.Guid.ToString()); }
                        s.Inventory.TryToRemove(g);
                        g.Destroy();
                    }
                }
            }
            finally { moonF.SetValue(null, moon); }
            if (got < kMsfUfoRolls / 2) throw new McpException("ufogemweights_force: only " + got + " of " + kMsfUfoRolls + " rewards reached " + s.FullName + "'s inventory");
            sMsfFacts = "EA's CarUFO.TravelTo.GiveReward x" + kMsfUfoRolls + " for " + s.FullName + " (Moon weights gems only): " + got + " gems, " + late
                + " of them from the last 5 of the 10 (" + (lateNames.Count == 0 ? "none" : string.Join(",", lateNames.ToArray())) + ")";
            sMsfVerdict = late == 0 ? "BROKEN" : "FIXED";
        }

        // ---- horsethoughtballoon ----
        static void MsfBalloon()
        {
            Sim actor = sMsfSim, target = sMsfSim2;
            if (target == null || target.HasBeenDestroyed) throw new McpException("horsethoughtballoon_force: the target Sim is gone");
            float chance = (float)MsfField(typeof(Sim.FeedHarvestable), "kThoughtBalloonChance").GetValue(null);
            if (!(chance > 1f)) throw new McpException("horsethoughtballoon_force: kThoughtBalloonChance is " + chance + ", already a 0-1 chance (a tuning mod?)");
            MsfFeedProbe probe = (MsfFeedProbe)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(MsfFeedProbe));
            StateMachineClient smc = (StateMachineClient)Activator.CreateInstance(typeof(StateMachineClient), true);
            GC.SuppressFinalize(smc);  // never acquired: no driver to release
            GC.SuppressFinalize(probe);
            for (int n = 0; n < kMsfRolls; n++) Sim.FeedHarvestable.StartFeedHarvestable(actor, target, probe, smc);
            sMsfFacts = "EA's StartFeedHarvestable x" + kMsfRolls + ", " + actor.FullName + " feeding " + target.FullName + " (horse " + target.IsHorse
                + "): balloon roll passed " + probe.Reads + "/" + kMsfRolls + " (kThoughtBalloonChance " + chance + " on a 0-1 roll)";
            sMsfVerdict = probe.Reads == kMsfRolls ? "BROKEN" : probe.Reads > 0 ? "FIXED" : "NOBUG";
        }
    }
}
