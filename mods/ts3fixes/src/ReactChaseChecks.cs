using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of ReactChase.cs (docs/12764). Real: the order, its walk and what comes after it. Forced: the target does not walk, it is set some metres further on along
    // the way to another lot whenever the follower comes near, so that it is never reached. Makes its own Sims on a community lot and takes them away.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sRchtMade = new List<SimDescription>();
        static Household sRchtFamily;
        static Lot sRchtLot, sRchtOther;
        static Vector3 sRchtStart, sRchtBeside;
        static string sRchtSaid = "", sRchtAsked = "";
        static bool sRchtBusy;

        public static object PetReactStayCheck(string what) { return RchtCheck("petreactstay", what, kRchPet, true); }
        public static object FollowLimitCheck(string what) { return RchtCheck("followlimit", what, kRchFollow, false); }

        // "make" and "force" run in a task of their own; ask again until the answer is there.
        static object RchtCheck(string sw, string what, int slot, bool pet)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sRchtBusy) return head + "running";
            if (what != "result" && what != "clean" && sRchtSaid.Length > 0 && sRchtAsked == key) return head + sRchtSaid;
            if (what == "make" || what == "force")
            {
                sRchtBusy = true;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { RchtRun(head, key, what, slot, pet, on); }
                    finally { sRchtBusy = false; }
                }));
                return head + "running";
            }
            return RchtRun(head, key, what, slot, pet, on);
        }

        static string RchtRun(string head, string key, string what, int slot, bool pet, bool on)
        {
            string line = head;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += RchtClean();
                else
                {
                    string r = what == "make" ? RchtMake(pet) : what == "force" ? RchtForce(slot, pet, on) : "unknown word; verdict: SETUP";
                    sRchtSaid = r; sRchtAsked = key;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string f = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ");
                if (what == "make" || what == "force") { sRchtSaid = f; sRchtAsked = key; }
                line += f;
            }
            DiagLine(line);
            return line;
        }

        static Sim RchtSim(int i) { return i < sRchtMade.Count ? sRchtMade[i].CreatedSim : null; }

        // family null: the two strangers' own household
        static void RchtJoin(SimDescription d, string name, Household family)
        {
            if (family != null)
            {
                d.FirstName = name;
                d.LastName = "Rchfollow";
                family.Add(d);
                sRchtMade.Add(d);
                return;
            }
            if (sRchtFamily == null) { sRchtFamily = Household.Create(); sRchtFamily.Name = "Rchfollow"; }
            d.FirstName = name;
            d.LastName = "Rchfollow";
            sRchtFamily.Add(d);
            sRchtMade.Add(d);
        }

        static string RchtClean()
        {
            string bad = "";
            int n = sRchtMade.Count;
            foreach (SimDescription d in sRchtMade)
                try
                {
                    Sim s = d.CreatedSim;
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) { sRchWalks.Remove(s.ObjectId); s.Destroy(); }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sRchtMade.Clear();
            sRchOwnSim = sRchOwnTarget = ObjectGuid.InvalidObjectGuid;
            sRchtFamily = null; sRchtLot = null; sRchtOther = null; sRchtSaid = ""; sRchtAsked = "";
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // A free place near "near" that "s" could walk to from where it stands.
        static bool RchtSpot(Sim s, Vector3 near, float off, bool walk, out Vector3 at)
        {
            Vector3 facing;
            near.y = World.GetTerrainHeight(near.x, near.z);
            if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) || RchFar(at, near) > off || !World.IsPositionOutside(at)) return false;
            TerrainType kind = World.GetTerrainType(at);
            if (kind == TerrainType.WorldSea || kind == TerrainType.LotPool) return false;
            if (!walk) return true;
            Route way = s.CreateRoute();
            way.PlanToPointRadialRange(at, 0f, 1f);
            return way.PlanResult.Succeeded();
        }

        static Vector3 RchtTurn(Vector3 v, double a)
        {
            float co = (float)Math.Cos(a), si = (float)Math.Sin(a);
            return new Vector3(v.x * co - v.z * si, 0f, v.x * si + v.z * co);
        }

        // Two ordinary community lots near each other, with room on the first.
        static string RchtMake(bool pet)
        {
            string old = RchtClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; ready False";
            if (pet && !GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; ready False";
            RchtJoin(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), "Lea", null);
            SimDescription fd = pet ? GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog)
                : Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (fd == null) return "no follower made; ready False";
            // the game lets a pet take this reaction on its own home lot only (tuning), so the dog joins the played family for the test
            Household played = pet ? Household.ActiveHousehold : null;
            Lot home = played != null ? played.LotHome : null;
            if (pet && home == null) return "no played family with a home; ready False";
            RchtJoin(fd, "Fin", played);
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l != home && !l.IsCommunityLot || l.IsHouseboatLot() || l.IsDivingLot || l.IsPortLot() || l.ResortManager != null || l.LotType == LotType.Tutorial || l != home && l == LotManager.ActiveLot) continue;
                CommercialLotSubType k = l.CommercialLotSubType;
                bool roomy = k == CommercialLotSubType.kSmallPark || k == CommercialLotSubType.kBigPark;
                lots.Insert(roomy ? 0 : lots.Count, l);
            }
            Sim lead = null;
            int tried = 0;
            foreach (Lot l in lots)
            {
                if (pet && l != home) continue;
                Lot other = null;
                float least = pet ? 1500f : 300f;  // only the direction she walks off to
                Vector3 mid = l.GetCenterPosition();
                foreach (Lot o in lots)
                {
                    float d = o == l ? 0f : RchFar(mid, o.GetCenterPosition());
                    if (d > 40f && d < least) { least = d; other = o; }
                }
                if (other == null) continue;
                tried++;
                if (lead == null) { lead = sRchtMade[0].Instantiate(mid); if (lead == null) return "no test Sim; ready False"; lead.Autonomy.IncrementAutonomyDisabled(); }
                Vector3 go = (other.GetCenterPosition() - mid).Normalize();
                go.y = 0f;
                for (int i = 0; i < 5; i++)
                {
                    Vector3 near = i == 0 ? mid : (mid + l.Corners[i - 1]) * 0.5f, at, beside;
                    if (!RchtSpot(lead, near, 8f, false, out at) || LotManager.GetLotAtPoint(at) != l) continue;
                    lead.SetPosition(at);
                    if (!RchtSpot(lead, at - go * 9f, 4f, true, out beside) || LotManager.GetLotAtPoint(beside) != l || RchFar(at, beside) < 5f) continue;
                    Sim follow = fd.Instantiate(beside);
                    if (follow == null) return "no follower; ready False";
                    follow.Autonomy.IncrementAutonomyDisabled();
                    sRchtLot = l; sRchtOther = other; sRchtStart = at; sRchtBeside = beside;
                    return "follower " + RchFar(at, beside).ToString("0") + " m from the target, the other lot " + least.ToString("0") + " m away; ready True";
                }
            }
            return "no room, lots tried " + tried + "; ready False";
        }

        sealed class RchtTrip { public int[] Own = new int[10]; public bool Taken, Left, Over; public float Minutes, AfterLeft, Walked, Gap, Nearest = 999f; }

        static InteractionInstance RchtOrder(Sim follow, Sim lead, bool pet, bool player)
        {
            InteractionDefinition d = pet ? PetReactions.ReactNeutralPet.Singleton : (InteractionDefinition)Sim.AskToBehave.Singleton;
            return d.CreateInstance(lead, follow, new InteractionPriority(player ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.High), !player, true);
        }

        // Sets the target further on towards "goal"; tries a little to the side when the way is blocked.
        static bool RchtOn(Sim lead, Vector3 goal)
        {
            Vector3 go = goal - lead.Position;
            go.y = 0f;
            if (go.Length() < 1f) return false;
            go = go.Normalize();
            for (int far = 7; far <= 28; far += 7)
                for (int side = 0; side < 5; side++)
                {
                    Vector3 at;
                    double a = (side + 1) / 2 * 0.5 * (side % 2 == 0 ? 1 : -1);
                    if (!RchtSpot(lead, lead.Position + RchtTurn(go, a) * far, 4f, true, out at)) continue;
                    lead.SetPosition(at);
                    return true;
                }
            return false;
        }

        static RchWalk RchtWalk(float gap, DateAndTime since)
        {
            RchWalk w = new RchWalk();
            w.Gap = w.Best = gap;
            w.Since = since;
            return w;
        }

        // The rule itself with made-up numbers: no walk here is long enough to show it.
        static string RchtRule(float limit, out bool right)
        {
            bool far = true, round = true;
            float ended = -1f;
            DateAndTime start = SimClock.CurrentTime();
            RchWalk a = RchtWalk(200f, start), b = RchtWalk(8f, start), d = RchtWalk(50f, start);
            for (int m = 1; m <= 90; m++)
            {
                DateAndTime now = SimClock.Add(start, TimeUnit.Minutes, m);
                if (RchWhy(a, 200f - 2f * m, 6f, false, now, limit) != 0) far = false;
                if (ended < 0f && RchWhy(b, 8f, 6f + m, false, now, limit) == 6) ended = m;
                if (RchWhy(d, 50f + Math.Min(m, 20), 0f, false, now, limit) != 0) round = false;
            }
            bool stops = ended > limit - 1.5f && ended < limit + 2.5f;
            right = far && stops && round;
            return "rule: a target 200 m away can be reached " + far + ", a chase without end is over after " + ended.ToString("0") + " min " + stops + ", a way round is no reason " + round + "; ";
        }

        // One order from its start to its end, or until the follower went after the target for "most" minutes after it left the lot.
        static RchtTrip RchtGo(bool pet, bool player, bool leads, float most)
        {
            Sim lead = RchtSim(0), follow = RchtSim(1);
            lead.SetObjectToReset();
            follow.SetObjectToReset();
            Simulator.Sleep(30);
            lead.SetPosition(sRchtStart);
            follow.SetPosition(sRchtBeside);
            lead.Motives.MaxEverything();
            follow.Motives.MaxEverything();
            Simulator.Sleep(30);
            sRchWalks.Remove(follow.ObjectId);
            Array.Clear(sRchOwn, 0, sRchOwn.Length);
            sRchOwnSim = follow.ObjectId;
            sRchOwnTarget = lead.ObjectId;
            RchtTrip t = new RchtTrip();
            InteractionInstance order = RchtOrder(follow, lead, pet, player);
            t.Taken = follow.InteractionQueue.Add(order);
            if (!t.Taken) return t;
            DateAndTime since = SimClock.CurrentTime(), left = since;
            Vector3 was = follow.Position;
            bool back = false;
            int stuck = 0;
            while (SimClock.ElapsedTime(TimeUnit.Minutes, since) < 90f)
            {
                Simulator.Sleep(5);
                if (lead.HasBeenDestroyed || follow.HasBeenDestroyed) break;
                float step = RchFar(follow.Position, was);
                if (step < 20f) t.Walked += step;
                was = follow.Position;
                t.Gap = RchFar(follow.Position, lead.Position);
                if (t.Gap < t.Nearest) t.Nearest = t.Gap;
                t.Minutes = SimClock.ElapsedTime(TimeUnit.Minutes, since);
                if (t.Left) t.AfterLeft = SimClock.ElapsedTime(TimeUnit.Minutes, left);
                if (!follow.InteractionQueue.HasInteraction(order)) { t.Over = true; break; }
                if (t.Left && t.AfterLeft >= most) break;
                if (!leads || t.Gap > 12f || stuck > 20) continue;
                if (RchFar(lead.Position, sRchtOther.GetCenterPosition()) < 15f) back = true;  // there; now past the first lot and round again
                if (RchtOn(lead, back ? sRchtStart + (sRchtStart - sRchtOther.GetCenterPosition()).Normalize() * 200f : sRchtOther.GetCenterPosition())) stuck = 0; else stuck++;
                if (!t.Left && LotManager.GetLotAtPoint(lead.Position) != sRchtLot) { t.Left = true; left = SimClock.CurrentTime(); }
            }
            sRchOwn.CopyTo(t.Own, 0);
            sRchOwnSim = sRchOwnTarget = ObjectGuid.InvalidObjectGuid;
            if (!t.Over) follow.SetObjectToReset();
            Simulator.Sleep(30);
            return t;
        }

        static string RchtSay(RchtTrip t)
        {
            return "taken " + t.Taken + ", target left the lot " + t.Left + ", over " + t.Over + " " + t.AfterLeft.ToString("0.0") + " min after that, went " + t.Walked.ToString("0") + " m in "
                + t.Minutes.ToString("0.0") + " min, " + t.Gap.ToString("0") + " m apart at the end";
        }

        static string RchtForce(int slot, bool pet, bool on)
        {
            if (RchtSim(0) == null || RchtSim(1) == null || sRchtLot == null) return "make first; verdict: SETUP";
            int[] c = PatchCounters();
            for (int i = 0; i < 10; i++) c[slot + i] = 0;  // for the step "result"; the verdict uses the numbers of the two test Sims only
            bool rule;
            string line = RchtRule(pet ? kRchPetMinutes : kRchFollowMinutes, out rule);
            RchtTrip stays = RchtGo(pet, false, false, 1f);
            bool met = stays.Over && stays.Nearest < 5f && stays.Own[0] + stays.Own[1] == 0 && stays.Own[3] > 0;
            line += "target stays: reached " + met + " (" + stays.Nearest.ToString("0.0") + " m, walks looked at " + stays.Own[3] + "); ";
            bool obeys = true;
            if (!pet)
            {
                RchtTrip own = RchtGo(false, true, true, 5f);
                obeys = own.Left && !own.Over && own.Own[0] + own.Own[1] + own.Own[3] == 0;
                line += "the player's order follows " + obeys + " (" + RchtSay(own) + "); ";
            }
            RchtTrip t = RchtGo(pet, false, true, 35f);
            line += "target leaves: " + RchtSay(t) + ", ended for lot/distance/time " + t.Own[4] + "/" + t.Own[5] + "/" + t.Own[6] + ", errors of unknown orders in the town " + c[kRchEarly];
            if (!rule) return line + "; verdict: WRONG";
            if (!met || !obeys || !t.Taken || !t.Left && !t.Over) return line + "; verdict: SETUP";
            bool bad = !t.Over && t.Left && t.AfterLeft >= 35f && t.Walked > 40f && t.Own[0] > 0 && t.Own[1] == 0;
            bool good = t.Over && t.Own[1] == 1 && t.Gap > 5f && t.AfterLeft < 20f;
            return line + "; verdict: " + (bad && !on ? "BROKEN" : good && on ? "FIXED" : "WRONG");
        }
    }
}
