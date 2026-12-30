using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // strangerindoors_force (repro strangerindoors-force, docs/2282): a karaoke machine and a snack bowl in a room of the played home (or of a
    // neighbour, when the played one is closed), and a Sim of the town whom nobody
    // let in. Asked is EA's own score of "Sing Alone" for his free will: indoors as a stranger, indoors as a greeted guest, and in the garden.
    //   {op:"make"} puts the machine in a room, {op:"room"} asks there and moves it outdoors, {op:"garden"} asks there and gives the verdict.
    public static partial class Handlers
    {
        static KaraokeMachine sSgiBox;
        static SnackBowl sSgiBowl;
        static Sim sSgiWho;
        static Lot sSgiHome;
        static float sSgiStranger, sSgiGuest, sSgiEater, sSgiGuestEater;

        static void RegisterForceStrangerIndoors() { Dispatcher.Register("strangerindoors_force", ForceStrangerIndoors); }

        static float SgiSnack(Sim who)
        {
            foreach (InteractionObjectPair p in sSgiBowl.Interactions)
                if (p.InteractionDefinition.GetType().FullName.Contains("+HaveSomeSnack+"))
                {
                    who.Motives.SetValue(CommodityKind.Hunger, -60f);
                    return who.Autonomy.CalculateScore(p);
                }
            throw new McpException("the bowl has no Have Some");
        }

        static float SgiAsk(Sim who)
        {
            foreach (InteractionObjectPair p in sSgiBox.Interactions)
                if (p.InteractionDefinition.GetType().FullName.Contains("+SingAlone+"))
                {
                    who.Motives.SetValue(CommodityKind.Fun, -60f);
                    return who.Autonomy.CalculateScore(p);
                }
            throw new McpException("the machine has no Sing Alone");
        }

        // Something that stands in a room of that home which the stranger may enter: no locked door on the way.
        static GameObject SgiRoom(Lot home)
        {
            if (home == sSgiWho.LotHome || home == sSgiWho.LotCurrent || sSgiWho.IsGreetedOnLot(home) || home.FindMailbox() == null) return null;
            foreach (GameObject o in home.GetObjects<GameObject>())
                if (o.InWorld && !(o is Sim) && !o.IsOutside && o.RoomId > 0 && sSgiWho.IsAllowedInRoom(home.LotId, o.RoomId)) return o;
            return null;
        }

        static object ForceStrangerIndoors(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "make")
            {
                if (sSgiBox != null && !sSgiBox.HasBeenDestroyed) sSgiBox.Destroy();
                GameObject spot = null;
                for (int i = 0; i < 6 && spot == null; i++)
                {
                    sSgiWho = TbNpc(delegate(Sim s) { return s.IsOutside && s.Service == null && s.SimDescription.YoungAdultOrAdult && !s.SimDescription.IsVisuallyPregnant; });
                    if (sSgiWho == null) throw new McpException("no Sim of the town is outdoors");
                    spot = SgiRoom(Household.ActiveHousehold.LotHome);
                    if (spot == null)
                        foreach (Lot l in LotManager.AllLots)
                            if (l.Household != null && l.IsResidentialLot && !l.IsDormitoryLot && !l.HasVirtualResidentialSlots && (spot = SgiRoom(l)) != null) break;
                }
                if (spot == null) throw new McpException("no private home has a room that is open to a stranger");
                sSgiHome = spot.LotCurrent;
                sSgiBox = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("KaraokeMachineModern", ProductVersion.EP6) as KaraokeMachine;
                if (sSgiBox == null) throw new McpException("no karaoke machine (Showtime is not installed)");
                sSgiBox.SetPosition(spot.Position);
                sSgiBox.AddToWorld();
                if (sSgiBowl != null && !sSgiBowl.HasBeenDestroyed) sSgiBowl.Destroy();
                sSgiBowl = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("BowlSnack", ProductVersion.EP6, "Sims3.Gameplay.Objects.Miscellaneous.SnackBowl", new SnackBowlInitParameters(SnackBowlType.Chips)) as SnackBowl;
                if (sSgiBowl == null) throw new McpException("no snack bowl (Showtime is not installed)");
                sSgiBowl.SetPosition(spot.Position);
                sSgiBowl.AddToWorld();
                r["line"] = "karaoke machine next to " + spot.GetType().Name + " in room " + spot.RoomId + (sSgiHome == Household.ActiveHousehold.LotHome ? " of the played home" : " of a neighbour's home") + ", asked is " + sSgiWho.FullName;
                return r;
            }
            if (sSgiBox == null || sSgiWho == null || sSgiWho.HasBeenDestroyed) throw new McpException("op make first");
            if (op == "room")
            {
                if (sSgiBox.IsOutside || sSgiBox.LotCurrent != sSgiHome) throw new McpException("the machine is not in a room yet");
                sSgiStranger = SgiAsk(sSgiWho);
                sSgiEater = SgiSnack(sSgiWho);
                sSgiWho.GreetSimOnLot(sSgiHome);
                try { sSgiGuest = SgiAsk(sSgiWho); sSgiGuestEater = SgiSnack(sSgiWho); }
                finally { sSgiWho.Household.RemoveGreetedLotForHousehold(sSgiHome, sSgiWho.ObjectId); }
                sSgiBox.SetPosition(sSgiHome.FindMailbox().Position);
                sSgiBowl.Destroy();
                r["line"] = "indoors: stranger " + sSgiStranger.ToString("0.00") + ", greeted guest " + sSgiGuest.ToString("0.00") + "; snack bowl: " + sSgiEater.ToString("0.00") + " and " + sSgiGuestEater.ToString("0.00");
                return r;
            }
            if (!sSgiBox.IsOutside) throw new McpException("the machine is not outdoors yet");
            float garden = SgiAsk(sSgiWho);
            sSgiBox.Destroy();
            sSgiBox = null;
            bool on = ModOn("strangerindoors") == true;
            r["line"] = "strangerindoors force (switch " + (on ? "on" : "off") + "): stranger indoors " + sSgiStranger.ToString("0.00") + ", guest indoors " + sSgiGuest.ToString("0.00")
                + ", stranger in the garden " + garden.ToString("0.00") + ", snack bowl indoors " + sSgiEater.ToString("0.00") + " and " + sSgiGuestEater.ToString("0.00")
                + "; verdict: " + (sSgiGuest <= 0f || garden <= 0f || sSgiGuestEater <= 0f ? "WRONG ANSWER" : sSgiStranger > 0f && sSgiEater > 0f ? "BROKEN" : sSgiStranger <= 0f && sSgiEater <= 0f ? "FIXED" : "WRONG ANSWER");
            return r;
        }
    }
}
