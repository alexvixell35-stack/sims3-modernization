using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.Gameplay.Seasons;
using Sims3.SimIFace.Enums;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // cloudraystay_force (docs/12322; shared parts and op list: ForceMeteorZapHandlers.cs).
    // SIMULATED, nobody shoots: EA's order gets a cloud made as EA's PickOutcome makes it (effect on the target) and then EA's own ShootCloud.Cleanup
    // is called, which is what ends a shot that is broken off. The real order ended in the test town before a cloud was there.
    // cut: nobody else has the cloud. whole (control): the target's panic order has it already, as after a full shot; Cleanup must leave it alone.
    public static partial class Handlers
    {
        static object MzfCloudRun(Args a) { RequireLive(); return MzfOp("cloudraystay", 116945, a, "cut|whole", MzfCloudSetup); }

        static void MzfCloudSetup()
        {
            Sim target = MzfSim("Target", MzfHome(), false), shooter = MzfSim("Shooter", target.Position + new Vector3(2f, 0f, 0f), false);
            sMzfControl = sMzfCase == "whole";
            sMzfTrigger = delegate { MzfCloudGo(shooter, target); };
        }

        static void MzfCloudGo(Sim shooter, Sim target)
        {
            FieldInfo cloud = typeof(CloudRay.ShootCloud).GetField("mCloudEffect", kMzfAll);
            CloudRay.ShootCloud order = new CloudRay.ShootCloud.ShootCloudDefinition(true, true, false).CreateInstance(target, shooter, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as CloudRay.ShootCloud;
            if (order == null || cloud == null) throw new McpException("setup: EA's order to shoot a cloud couldn't be made");
            VisualEffect fx = VisualEffect.Create("ep8CloudRayRain");
            if (fx == null) { sMzfVoid = "the game made no cloud"; return; }
            sMzfUndo.Add(delegate { if (!MzfFxGone(fx)) { fx.Stop(); fx.Dispose(); } });
            fx.ParentTo(target, Sim.FXJoints.Pelvis);
            fx.Start();
            cloud.SetValue(order, fx);
            bool cut = sMzfCase == "cut";
            if (!cut)
            {
                CloudRay.PanicAboutCloud panic = CloudRay.PanicAboutCloud.Singleton.CreateInstance(target, target, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as CloudRay.PanicAboutCloud;
                if (panic == null) throw new McpException("setup: EA's panic order couldn't be made");
                panic.IsRainCloud = true; panic.CloudEffect = fx;
                if (!target.InteractionQueue.Add(panic)) { sMzfVoid = "the panic order was refused"; return; }
            }
            bool before = MzfFxGone(fx);
            order.Cleanup();  // EA's method, with our hook
            bool gone = MzfFxGone(fx);
            sMzfFacts = "SIMULATED shot, target has the panic order with the cloud " + MzfYes(!cut) + ", cloud there before the end " + MzfYes(!before) + ", gone after it " + MzfYes(gone);
            if (before) { sMzfVoid = "the cloud was gone before the end of the shot"; return; }
            sMzfBad = cut && !gone;
            sMzfGood = cut ? gone : !gone;
        }

        static bool MzfFxGone(VisualEffect fx)
        {
            FieldInfo f = fx.GetType().GetField("mDisposed", kMzfAll);
            if (f == null) throw new McpException("the effect doesn't say whether it was disposed");
            return (bool)f.GetValue(fx);
        }
    }
}
