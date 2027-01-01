using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Words bedgo, bedblock, bedload, bedlook, bedclean of WooHooSnapCheck (docs/12697): a Sim lying on the closed side of a double bed after a load.
    // Real: a grown Sim of the family goes to bed by EA's own order, a bookcase or dresser closes that side, EA's own question and its order to get up.
    // Forced: the bookcase is put there after the Sim lay down (our snap would do the rest), and the load is only its event, no game is saved.
    public static partial class Fixes
    {
        static ulong sBxSim, sBxBed, sBxBlock;

        static InteractionDefinition BxOrder(string name)
        {
            return (InteractionDefinition)typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds." + name).GetField("Singleton", kInstAll | System.Reflection.BindingFlags.Static).GetValue(null);
        }

        static string BxCheck(string what)
        {
            string line = "woohoosnap " + what + " (woohoosnaphh " + (ShortcutOn("woohoosnaphh") ? "on" : "off") + "): ";
            try { line += BxStep(what); }
            catch (ResetException) { throw; }
            catch (Exception e) { line += "failed: " + e.GetType().Name + " " + e.Message; }
            DiagLine(line);
            return line;
        }

        static string BxStep(string what)
        {
            Sim me = GameObject.GetObject(new ObjectGuid(sBxSim)) as Sim;
            Bed bed = GameObject.GetObject(new ObjectGuid(sBxBed)) as Bed;
            GameObject block = GameObject.GetObject(new ObjectGuid(sBxBlock)) as GameObject;
            if (what == "bedclean")
            {
                if (block != null) block.Destroy();
                if (me != null) sBuExits.Remove(me.ObjectId.Value);
                sBuLoadedBeds.Clear();
                sBxSim = sBxBed = sBxBlock = 0UL;
                return "test things taken away True";
            }
            if (what == "bedgo")
            {
                Sim sel = Sim.ActiveActor;
                if (sel == null || sel.Household == null || sel.LotHome == null) return "ready False: no selected Sim with a home; verdict: SETUP";
                me = null; bed = null;
                foreach (Sim s in sel.Household.Sims)
                    if (s.SimDescription.YoungAdultOrAbove && s.LotCurrent == sel.LotHome && BuBedOf(s) == null && (me == null || me == sel)) me = s;
                foreach (Bed b in sel.LotHome.GetObjects<Bed>())
                    if (b is BedDouble && b.CanBeUsedAsBed && !b.InUse) { bed = b; break; }
                if (me == null || bed == null) return "ready False: grown Sim at home " + (me != null) + ", free double bed " + (bed != null) + "; verdict: SETUP";
                me.InteractionQueue.CancelAllInteractions();
                bool added = me.InteractionQueue.Add(BxOrder("EnterRelaxing").CreateInstance(bed, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                sBxSim = me.ObjectId.Value;
                sBxBed = bed.ObjectId.Value;
                return "ready " + added;
            }
            if (me == null || bed == null) return "no Sim or bed from bedgo; verdict: SETUP";
            if (what == "bedlook")
            {
                bool up = BuBedOf(me) == null;
                if (!up) return "out of bed False" + (me.InteractionQueue.Count == 0 ? "; verdict: BROKEN" : ", on the way");
                Vector3 to, fwd;
                World.FindGoodLocationParams f = new World.FindGoodLocationParams(bed.PositionOnFloor);
                f.RequiredRoomID = bed.RoomId;
                if (!GlobalFunctions.FindGoodLocation(me, f, out to, out fwd)) return "out of bed True, no free place in the bedroom; verdict: SETUP";
                Route r = me.CreateRoute();
                r.DoRouteFail = false;
                bool walks = r.PlanToPoint(to).Succeeded();
                return "out of bed True, can walk in the bedroom " + walks + "; verdict: " + (walks ? "FIXED" : "BROKEN");
            }
            BedData part = BuBedOf(me) == bed ? bed.GetPartContaining(me) : null;
            if (part == null) return "the Sim lies in the bed False (queue " + me.InteractionQueue.Count + ", " + (me.CurrentInteraction == null ? "idle" : me.CurrentInteraction.GetType().Name) + "), on the way";
            if (what == "bedblock")
            {
                if (block != null) return "the Sim lies in the bed True, side closed True";
                GameObject model = null;
                foreach (Bookshelf b in Sims3.Gameplay.Queries.GetObjects<Bookshelf>()) { model = b; break; }
                if (model == null) foreach (Dresser d in Sims3.Gameplay.Queries.GetObjects<Dresser>()) { model = d; break; }
                if (model == null) return "no bookcase or dresser in town; verdict: SETUP";
                Vector3 pos = bed.GetPositionOfSlot(part.RoutingSlot[0], me.SimDescription.AgeGenderSpecies, false);
                block = GlobalFunctions.CreateObject(model.GetResourceKey(), pos, bed.Level, bed.ForwardVector) as GameObject;
                if (block == null) return "the bookcase was not made; verdict: SETUP";
                sBxBlock = block.ObjectId.Value;
                return "the Sim lies in the bed True, side closed True";
            }
            // bedload: nobody is remembered, as after a load; then the event of a finished load
            sBuExits.Remove(me.ObjectId.Value);
            sBuLoadedBeds.Clear();
            bool before = part.IsRoutingSlotObstructed(me);
            BuBedsLoaded(null, EventArgs.Empty);
            bool after = part.IsRoutingSlotObstructed(me), kept = sBuExits.ContainsKey(me.ObjectId.Value);
            me.InteractionQueue.CancelAllInteractions();
            bool order = me.InteractionQueue.Add(BxOrder("GetOutOfBed").CreateInstance(bed, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            return "closed for the game " + before + "; after the load closed " + after + ", remembered " + kept + ", told to get up " + order
                + "; verdict: " + (!before ? "SETUP" : !after && kept ? "FIXED" : "BROKEN");
        }
    }
}
