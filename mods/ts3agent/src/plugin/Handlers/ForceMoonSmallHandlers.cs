using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;

namespace Ts3Agent
{
    // Forced repros for docs/6705 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   lunacywitness_force:   two NPCs next to each other; trigger queues EA's lunacy freak-out on one. BROKEN = the other has no Shocked
    //                          reaction in its queue or as its current action in the next seconds (watched every tick).
    //   moondiallight_force:   a moon dial with its light set to a wrong strength; trigger resets it with EA's reset.
    //                          BROKEN = the light still has the wrong strength.
    //   harvestmoonwish_force: the job calls Fixes.HarvestMoonWishSync (what a world load runs) and reads the wish's event.
    //                          BROKEN = the harvest wish waits for a rock.
    //                          EA's tuning allows the freak-out only on the Sim's own home lot, so in job r22-rt3a the second arm was refused
    //                          after he had walked away. Both arms take the same pair on the same two spots; op ready: both stand there idle
    //                          and EA allows it (whoever left is put back).
    // undo frees the NPCs and puts them back. The dial keeps its light, which the next morning's event sets anyway.
    public static partial class Handlers
    {
        static void RegisterForceMoonSmall()
        {
            Dispatcher.Register("lunacywitness_force", delegate (Args a) { return SmfqRun(a, 0); });
            Dispatcher.Register("moondiallight_force", delegate (Args a) { return SmfqRun(a, 1); });
            Dispatcher.Register("harvestmoonwish_force", delegate (Args a) { return SmfqRun(a, 2); });
        }

        static readonly string[] kSmfqSwitch = { "lunacywitness", "moondiallight", "harvestmoonwish" };
        static readonly int[] kSmfqWould = { 56100, 56103, 56106 };
        const BindingFlags kSmfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSmfqBase;
        static bool sSmfqSet;
        const float kSmfqWrong = 0.25f;  // no phase has this strength
        static Sim sSmfqA, sSmfqB;
        static MoonDial sSmfqDial;
        static bool sSmfqReacted, sSmfqHeld;
        static ulong sSmfqKeepA, sSmfqKeepB;               // the pair of the last arm, its two spots, and where the witness came from
        static Vector3 sSmfqAtA, sSmfqAtB, sSmfqFromB;
        static string sSmfqSeen;
        static string sSmfqLeft;

        const float kSmfqNear = 2.5f;  // our number: inside the 3 m of EA's broadcaster

        // EA's Shocked: queued when the witness stands idle, else played as an overlay that never enters the queue.
        static string SmfqShocked(Sim s)
        {
            ReactionInteraction now = s.InteractionQueue.GetHeadInteraction() as ReactionInteraction;
            if (now != null && now.ReactionType == ReactionTypes.Shocked) return "ReactionInteraction";
            List<OverlayInstance> play = sSmfqOverlays == null || s.OverlayComponent == null ? null : sSmfqOverlays.GetValue(s.OverlayComponent) as List<OverlayInstance>;
            if (play != null) foreach (OverlayInstance o in play) if (o != null && o.Overlay != null && o.Overlay.ReactionName == ReactionTypes.Shocked) return "overlay";
            return null;
        }
        static readonly FieldInfo sSmfqOverlays = typeof(OverlayComponent).GetField("mActiveOverlayInstances", kSmfqAll);

        // Null when EA's pulse can reach the witness, else what is in the way.
        static string SmfqFar()
        {
            float d = (sSmfqA.Position - sSmfqB.Position).Length();
            if (d > kSmfqNear) return "the witness is " + d.ToString("0.0") + " m away";
            if (!Lot.AreInSameRoom(sSmfqB, sSmfqA)) return "the witness is in another room";
            if (sSmfqB.Conversation != null || !(sSmfqB.Posture is Sim.StandingPosture)) return "the witness " + (sSmfqB.Conversation != null ? "talks" : "does not stand but is in " + (sSmfqB.Posture == null ? "no posture" : sSmfqB.Posture.GetType().Name));
            return sSmfqB.CanReact(AutonomyLevel.One) ? null : "the witness cannot react";
        }

        static void SmfqStay(Sim s, Vector3 at)
        {
            if ((s.Position - at).Length() < 1f) return;
            InteractionInstance now = s.InteractionQueue.GetHeadInteraction();
            if (now is Sim.LunacyFreakOut) return;
            sSmfqLeft = (s == sSmfqB ? "the witness" : "the other Sim") + " was leaving with " + (now == null ? "no order" : now.GetType().Name) + " and is put back";
            if (now != null) s.InteractionQueue.CancelInteraction(now.Id, ExitReason.CanceledByScript);
            s.SetPosition(at);
        }

        // Watches the witness while the action runs: only EA's Shocked counts.
        static void SmfqWatch()
        {
            for (int i = 0; i < 600 && sSmfqB != null && !sSmfqB.HasBeenDestroyed && !sSmfqReacted; i++)
            {
                string seen = SmfqShocked(sSmfqB);
                if (seen != null) { sSmfqReacted = true; sSmfqSeen = seen; }
                else if (sSmfqA != null && !sSmfqA.HasBeenDestroyed)
                {
                    // 29 Dec run: a Sim walked home before the freak-out, 400 m between the two; both stay where they were put
                    SmfqStay(sSmfqA, sSmfqAtA);
                    SmfqStay(sSmfqB, sSmfqAtB);
                }
                Simulator.Sleep(3u);
            }
        }

        static object SmfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kSmfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { SmfqUndo(); sSmfqSet = true; SmfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sSmfqSet; SmfqUndo(); return r; }
            if (!sSmfqSet) throw new McpException(sw + "_force: run op setup first");
            if (op == "ready" && part == 0) { string not = SmfqNotReady(); r["ready"] = not == null; r["why"] = not; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 56108) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sSmfqBase = (int[])c.Clone(); SmfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|ready|trigger|read|undo");
            if (sSmfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kSmfqWould[part];
            int would = c[ws] - sSmfqBase[ws], fixd = c[ws + 1] - sSmfqBase[ws + 1], err = c[ws + 2] - sSmfqBase[ws + 2];
            bool bug;
            string detail = SmfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static InteractionInstance SmfqFreakOut(Sim s)
        {
            return ((InteractionDefinition)Sim.LunacyFreakOut.Singleton).CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
        }

        static void SmfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kSmfqSwitch[part];
            if (part == 2) return;
            if (part == 1)
            {
                foreach (MoonDial d in Sims3.Gameplay.Queries.GetObjects<MoonDial>()) if (d != null && d.InWorld && !d.InUse) { sSmfqDial = d; break; }
                if (sSmfqDial == null) throw new McpException(sw + "_force: no moon dial (the repro's buy_object step buys one; Supernatural needed)");
                World.LightSetDimmer(sSmfqDial.ObjectId, kSmfqWrong);
                if (Math.Abs(World.LightGetDimmer(sSmfqDial.ObjectId) - kSmfqWrong) > 0.001f) throw new McpException(sw + "_force: the dial's light cannot be set");
                return;
            }
            string no = null;
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            Sim keepA = SmfqById(all, sSmfqKeepA), keepB = SmfqById(all, sSmfqKeepB);
            bool again = keepA != null && keepB != null;  // an id that is not in this world is just not found
            if (again) { sSmfqA = keepA; sSmfqB = keepB; }
            else foreach (Sim s in all)
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.Service != null
                    || s.SimDescription.AssignedRole != null || s.IsSleeping || s.LotCurrent == null || s.LotCurrent.IsWorldLot || !s.IsOutside) continue;
                if (!ForceHelp.Unfog(s)) continue;
                if (sSmfqA != null) { sSmfqB = s; break; }
                string why = ForceHelp.Refused(SmfqFreakOut(s));
                if (why == null) sSmfqA = s; else no = s.FullName + ": " + why;
            }
            if (sSmfqB == null) throw new McpException(sw + "_force: not two free adult NPCs outside on a lot whom EA allows the freak-out" + (no != null ? " (" + no + ")" : ""));
            r["sim"] = sSmfqA.FullName; r["witness"] = sSmfqB.FullName;
            foreach (Sim s in new Sim[] { sSmfqA, sSmfqB }) { s.Autonomy.IncrementAutonomyDisabled(); s.InteractionQueue.CancelAllInteractions(); }
            sSmfqHeld = true;
            sSmfqFromB = sSmfqB.Position;
            if (again) { sSmfqA.SetPosition(sSmfqAtA); sSmfqB.SetPosition(sSmfqAtB); return; }
            World.FindGoodLocationParams near = new World.FindGoodLocationParams(sSmfqA.Position);
            near.MaximumSearchRadius = kSmfqNear;
            if (!GlobalFunctions.PlaceAtGoodLocation(sSmfqB, near, false)) throw new McpException(sw + "_force: no free spot next to " + sSmfqA.FullName);
            sSmfqAtA = sSmfqA.Position; sSmfqAtB = sSmfqB.Position;
            sSmfqKeepA = sSmfqA.SimDescription.SimDescriptionId; sSmfqKeepB = sSmfqB.SimDescription.SimDescriptionId;
        }

        static Sim SmfqById(Sim[] all, ulong id)
        {
            if (id != 0) foreach (Sim s in all) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.SimDescriptionId == id) return s;
            return null;
        }

        // Null when both stand on their spots with nothing to do and EA allows the freak-out; else why not, after a push in that direction.
        static string SmfqNotReady()
        {
            string not = null;
            foreach (Sim s in new Sim[] { sSmfqA, sSmfqB })
            {
                if (s == null || s.HasBeenDestroyed) throw new McpException("lunacywitness_force: one of the two NPCs is gone");
                InteractionInstance now = s.InteractionQueue.GetHeadInteraction();
                if (now != null) { not = s.FullName + " is busy with " + now.GetType().Name; s.InteractionQueue.CancelAllInteractions(); continue; }
                // a talk that still runs or a seat he kept (no order in the queue ends either): EA's own reset does
                if (s.Conversation != null || !(s.Posture is Sim.StandingPosture))
                {
                    not = s.FullName + " " + (s.Conversation != null ? "talks" : "is in " + (s.Posture == null ? "no posture" : s.Posture.GetType().Name)) + " and is reset";
                    s.SetObjectToReset();
                    continue;
                }
                Vector3 at = s == sSmfqA ? sSmfqAtA : sSmfqAtB;
                if ((s.Position - at).Length() > 0.5f) { not = s.FullName + " was away and is put back"; s.SetPosition(at); }
            }
            return not ?? SmfqFar() ?? ForceHelp.Refused(SmfqFreakOut(sSmfqA));
        }

        static void SmfqTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 2) return;
            if (part == 1) { sSmfqDial.SetObjectToReset(); return; }
            if (sSmfqB.InteractionQueue.GetHeadInteraction() != null) throw new McpException("lunacywitness_force: the witness is still busy");
            string far = SmfqFar();
            if (far != null) throw new McpException("lunacywitness_force: " + far);
            ForceHelp.Push("lunacywitness", sSmfqA, SmfqFreakOut(sSmfqA));
            sSmfqLeft = null;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(SmfqWatch));
        }

        static string SmfqRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = !sSmfqReacted;
                return "nobody reacted to the freak-out " + bug + " (" + (sSmfqReacted ? sSmfqSeen + ", " : "") + (sSmfqA.Position - sSmfqB.Position).Length().ToString("0.0") + " m" + (sSmfqLeft == null ? "" : ", " + sSmfqLeft) + ")";
            }
            if (part == 1)
            {
                float now = World.LightGetDimmer(sSmfqDial.ObjectId), want = MoonDial.kLunarLightIntensity[World.GetLunarPhase()];
                bug = Math.Abs(now - want) > 0.001f;
                return "dial light after a reset wrong " + bug + " (" + now + ", tonight " + want + ")";
            }
            DreamNodePrimitive p;
            if (!DreamsAndPromisesManager.sNodePrimitves.TryGetValue(203587028u, out p)) throw new McpException("harvestmoonwish_force: the wish is not there (Supernatural needed)");
            bug = p.TriggerEvent != EventTypeId.kHarvestedHarvestable;
            return "harvest wish waits for another event " + bug + " (" + p.TriggerEvent + ")";
        }

        static void SmfqUndo()
        {
            if (sSmfqHeld) foreach (Sim s in new Sim[] { sSmfqA, sSmfqB }) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); s.SetPosition(s == sSmfqA ? sSmfqAtA : sSmfqFromB); }
            sSmfqA = null; sSmfqB = null; sSmfqDial = null; sSmfqReacted = false; sSmfqHeld = false; sSmfqSeen = null;
            sSmfqSet = false; sSmfqBase = null;
        }
    }
}
