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
    // A test Sim with EA's Cloud Ray gets EA's order to shoot a cloud at another test Sim (rain; snow while it rains, because EA refuses rain then).
    // cut: the shooter is reset as soon as the cloud is there. whole (control): the shot ends as it should, the target panics, the cloud goes.
    public static partial class Handlers
    {
        static object MzfCloudRun(Args a) { RequireLive(); return MzfOp("cloudraystay", 116945, a, "cut|whole", MzfCloudSetup); }

        static void MzfCloudSetup()
        {
            Sim target = MzfSim("Target", MzfHome(), false), shooter = MzfSim("Shooter", target.Position + new Vector3(2f, 0f, 0f), false);
            MzfGive<CloudRay>(shooter, "cloudRay", ProductVersion.EP8);
            sMzfControl = sMzfCase == "whole";
            sMzfTrigger = delegate { MzfCloudGo(shooter, target); };
        }

        static void MzfCloudGo(Sim shooter, Sim target)
        {
            FieldInfo cloud = typeof(CloudRay.ShootCloud).GetField("mCloudEffect", kMzfAll);
            PrecipitationIntensity intensity = default(PrecipitationIntensity);
            bool rain = !(SeasonsManager.Enabled && SeasonsManager.IsRaining(out intensity));
            InteractionInstance order = new CloudRay.ShootCloud.ShootCloudDefinition(rain, true, false).CreateInstance(target, shooter, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!shooter.InteractionQueue.Add(order)) throw new McpException("the order to shoot was refused");
            VisualEffect fx = null;
            bool cut = sMzfCase == "cut", panicked = false;
            bool ended = MzfUntil(delegate
            {
                if (fx == null)
                {
                    fx = cloud.GetValue(order) as VisualEffect;
                    if (fx != null)
                    {
                        VisualEffect made = fx;
                        sMzfUndo.Add(delegate { if (!MzfFxGone(made)) { made.Stop(); made.Dispose(); } });
                        if (cut) shooter.SetObjectToReset();
                    }
                }
                bool panic = false;
                foreach (InteractionInstance i in target.InteractionQueue.InteractionList) if (i is CloudRay.PanicAboutCloud) panic = true;
                if (panic) panicked = true;
                return !MzfBusy(shooter, order) && !panic;
            }, 120f);
            if (fx == null) { sMzfVoid = "no cloud was made"; return; }
            DateAndTime end = SimClock.CurrentTime();
            MzfUntil(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, end) > 3f; }, 10f);
            bool gone = MzfFxGone(fx);
            sMzfFacts = (rain ? "rain" : "snow") + " cloud, shot broken off " + MzfYes(cut) + ", target panicked " + MzfYes(panicked) + ", cloud gone 3 Sim minutes later " + MzfYes(gone);
            if (!ended) sMzfVoid = "the shot never ended";
            else if (cut && panicked) sMzfVoid = "the target panicked although the shot was broken off";
            sMzfBad = cut && !gone;
            sMzfGood = gone;
        }

        static bool MzfFxGone(VisualEffect fx)
        {
            FieldInfo f = fx.GetType().GetField("mDisposed", kMzfAll);
            if (f == null) throw new McpException("the effect doesn't say whether it was disposed");
            return (bool)f.GetValue(fx);
        }
    }
}
