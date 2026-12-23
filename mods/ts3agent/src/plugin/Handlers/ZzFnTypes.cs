using System.Collections.Generic;
using Sims3.SimIFace;
using Sims3.Gameplay.Actors;
namespace Ts3Agent
{
    // local test merges only: delegate types for hooked EA methods that a repro calls (MethodInfo.Invoke on them throws TargetException)
    static partial class Handlers
    {
        delegate Sims3.Gameplay.EventSystem.ListenerAction ZzEvent(Sims3.Gameplay.EventSystem.Event e);
        delegate void ZzSmc(StateMachineClient smc, IEvent evt);
        delegate void ZzSims(Sim a, Sim b);
        delegate Sims3.Gameplay.Services.ServiceSituation ZzCreate(Sims3.Gameplay.Core.Lot lot, Sim worker, int cost, ObjectGuid id);
        delegate void ZzAdd(Sim worker, Sims3.Gameplay.Core.Lot lot, Sims3.Gameplay.Services.ServiceSituation s);
        delegate Sims3.Gameplay.Interfaces.IGameObject ZzPlan(Sims3.SimIFace.Route r);
        delegate void ZzSeat(Sims3.Gameplay.Objects.Plumbing.HotTubSeat s);
        delegate void ZzSim(Sim a);
        delegate void ZzClick(Sims3.UI.WindowBase w, Sims3.UI.UIButtonClickEventArgs e);
    }
}
