using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // The stage of a forced repro: a free place in the open on one lot, and test Sims who stand there with their needs filled and nothing
    // else to do. In the open no room is fogged and none is closed to a resident or a greeted guest. The same file on every branch that
    // needs it: change it on all of them or on none.
    public static partial class Handlers
    {
        sealed class TstgSim { public Sim Who; public Vector3 From; public float[] Needs; public bool Still; public Lot Greeted; }
        static readonly List<TstgSim> sTstg = new List<TstgSim>();
        static readonly CommodityKind[] kTstgNeeds = { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social };
        const int kTstgTries = 40;  // our number: places tried on one lot

        static TstgSim TstgOf(Sim s) { return sTstg.Find(delegate (TstgSim t) { return t.Who == s; }); }

        // Stands still until TstgBack: no autonomy, needs filled, orders called off. With reset a running order ends at once, but the reset
        // comes a moment later and empties the queue: give orders in a later step then.
        static void TstgHold(Sim s, bool reset)
        {
            TstgSim t = TstgOf(s);
            if (t == null)
            {
                t = new TstgSim();
                t.Who = s; t.From = s.Position; t.Needs = new float[kTstgNeeds.Length];
                for (int i = 0; i < kTstgNeeds.Length; i++) if (s.Motives.HasMotive(kTstgNeeds[i])) t.Needs[i] = s.Motives.GetValue(kTstgNeeds[i]);
                sTstg.Add(t);
            }
            if (!t.Still) { t.Still = true; for (int i = 0; i < kTstgHold; i++) s.Autonomy.IncrementAutonomyDisabled(); }
            foreach (CommodityKind k in kTstgNeeds) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            bool busy = s.CurrentInteraction != null;
            s.InteractionQueue.CancelAllInteractions();
            if (reset && busy) s.SetObjectToReset();
        }

        const int kTstgHold = 9;   // more than the fix willback (docs/12613) takes for a forgotten count

        // Autonomy back for a test that asks EA's autonomy itself; TstgBack does the rest.
        static void TstgWake(Sim s)
        {
            TstgSim t = TstgOf(s);
            if (t == null || !t.Still) return;
            t.Still = false;
            for (int i = 0; i < kTstgHold && !s.HasBeenDestroyed; i++) s.Autonomy.DecrementAutonomyDisabled();
        }

        static bool TstgTry(GameObject o, Vector3 at, Lot lot, float within)
        {
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(at);
            f.BooleanConstraints |= FindGoodLocationBooleans.AllowOnSlopes;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos) || TombRoomManager.IsPointInAFoggedRoom(pos) || (pos - at).Length() > within) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        // A free place in the open on that lot.
        static void TstgPlace(GameObject o, Lot lot)
        {
            if (lot == null || lot.IsWorldLot) throw new McpException("setup: the test needs a lot");
            if (TstgTry(o, lot.EntryPoint(), lot, float.MaxValue)) return;
            for (int i = 0; i < kTstgTries; i++) if (TstgTry(o, lot.GetRandomPosition(false, true), lot, float.MaxValue)) return;
            throw new McpException("setup: no free place in the open for the " + o.GetType().Name + " on the test lot (" + kTstgTries + " tried)");
        }

        static bool TstgNear(Sim s, GameObject by, float within) { return s.LotCurrent == by.LotCurrent && s.RoomId == by.RoomId && s.Level == by.Level && (s.Position - by.Position).Length() <= within; }

        // Beside an object or a Sim who is on the stage, welcome on the lot. Nothing happens to a Sim who stands there already.
        static void TstgBeside(Sim s, GameObject by, float within)
        {
            Lot lot = LotManager.GetLotAtPoint(by.Position);
            TstgGreet(s, lot);
            if (TstgNear(s, by, within)) return;
            for (int k = 0; k < 8; k++)
            {
                Vector3 to = by.Position + new Vector3(1.5f * (float)Math.Cos(k * Math.PI / 4), 0f, 1.5f * (float)Math.Sin(k * Math.PI / 4));
                if (TstgTry(s, to, lot, within - 1.5f)) return;
            }
            throw new McpException("setup: no free place for a test Sim within " + within + " m of the " + by.GetType().Name);
        }

        static void TstgGreet(Sim s, Lot lot)
        {
            TstgSim t = TstgOf(s);
            if (t == null || lot == null || lot.IsWorldLot || lot.IsCommunityLot || s.LotHome == lot || s.IsGreetedOnLot(lot)) return;
            s.GreetSimOnLot(lot);
            t.Greeted = lot;
        }

        static void TstgBack()
        {
            for (int k = sTstg.Count - 1; k >= 0; k--)
            {
                TstgSim t = sTstg[k];
                Sim s = t.Who;
                if (s == null || s.HasBeenDestroyed) continue;
                TstgWake(s);
                s.InteractionQueue.CancelAllInteractions();
                for (int i = 0; i < kTstgNeeds.Length; i++) if (s.Motives != null && s.Motives.HasMotive(kTstgNeeds[i])) s.Motives.SetValue(kTstgNeeds[i], t.Needs[i]);
                if (t.Greeted != null) s.RemoveSimGreetedOnLot(t.Greeted);
                s.SetPosition(t.From);
            }
            sTstg.Clear();
        }
    }
}
