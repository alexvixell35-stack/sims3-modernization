using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12310 (ops run | undo; run takes everything back itself). SIMULATED: nobody walks and nothing is ordered. For the
    // length of one call a townsperson is set down outdoors and indoors on a public lot, and EA's own lot test is asked about the seven orders.
    public static partial class Handlers
    {
        const BindingFlags kFowAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly string[] kFowName = { "karaoke watch", "karaoke dance", "speaker dance", "pool watch", "art scan", "hacky sack with", "puddle" };
        static readonly string[] kFowOrder =
        {
            "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine+WatchKaraokeMachine", "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine+DanceKaraokeMachine", "Sims3.Gameplay.Objects.Electronics.WallMountedSpeaker+Dance",
            "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable+WatchPool", "Sims3.Gameplay.Objects.Decorations.ScanWorkOfArt", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack+PlayHackyWith", "Sims3.Gameplay.Actors.Sim+AutonomousSplashInPuddle",
        };
        // Catalog numbers in the game's own files; 0 = the Sim himself.
        static readonly ulong[] kFowId = { 0x98D144, 0x98D144, 0x98D149, 0x98D15E, 0xC74, 0x98DADF, 0 };
        static readonly uint[] kFowGroup = { 0x58000000, 0x58000000, 0x58000000, 0x58000000, 0, 0x88000000, 0 };

        static void RegisterForceOutdoorWatch() { Dispatcher.Register("outdoorwatch_force", FowRun); }

        static object FowRun(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { r["undone"] = true; return r; }
            const int w = 119986;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Sim s = null;
            foreach (Sim x in LotManager.Actors)
                if (x != null && !x.HasBeenDestroyed && x.IsHuman && x.SimDescription != null && x.SimDescription.YoungAdultOrAbove && !x.IsSelectable && x.Household != Household.ActiveHousehold && x.Service == null && !x.SimDescription.HasActiveRole
                    && x.LotHome != null && x.LotCurrent != null && x.Parent == null && x.Autonomy != null) { s = x; break; }
            if (s == null) throw new McpException("setup: no free townsperson");
            Lot pub = null, home = null; Vector3 lawn = Vector3.Zero, yard = Vector3.Zero; GameObject inside = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot) continue;
                if (pub == null && l.IsCommunityLot && l.IsOpenVenue() && FowOpen(l, out lawn) && (inside = FowRoom(s, l)) != null) pub = l;
                if (home == null && l.IsResidentialLot && !l.HasVirtualResidentialSlots && l.Household != null && l.Household != Household.ActiveHousehold && l != s.LotHome && !s.IsGreetedOnLot(l) && FowOpen(l, out yard)) home = l;
            }
            if (pub == null || home == null) throw new McpException("setup: this town has no open public lot with a room and a lawn, or no neighbour's yard");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            List<GameObject> made = new List<GameObject>();
            InteractionObjectPair[] p = new InteractionObjectPair[kFowName.Length];
            Vector3 from = s.Position; object lot0 = FowField("mLotCurrent").GetValue(s), room0 = FowField("mRoomId").GetValue(s), level0 = FowField("mLevel").GetValue(s);
            int n = p.Length; string open, room, yardSay, ownSay, away;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    GameObject o = s;
                    if (kFowId[i] != 0)
                    {
                        o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(kFowId[i], 0x319E4F1D, kFowGroup[i])) as GameObject;
                        if (o != null) made.Add(o);
                    }
                    Type t = FowType(kFowOrder[i] + "+Definition");
                    if (o == null || t == null) throw new McpException("setup: no object or no order for " + kFowName[i] + " (a pack is missing?)");
                    p[i] = new InteractionObjectPair((InteractionDefinition)Activator.CreateInstance(t, true), o);
                    if (p[i].Tuning == null) throw new McpException("setup: no data row for " + kFowName[i]);
                }
                open = FowAsk(s, p, made, pub, pub, lawn, 0, 0);
                room = FowAsk(s, p, made, pub, pub, inside.Position, inside.RoomId, inside.Level);
                yardSay = FowAsk(s, p, made, home, home, yard, 0, 0);
                ownSay = FowAsk(s, p, made, s.LotHome, s.LotHome, lawn, 0, 0);
                away = FowAsk(s, p, made, home, pub, yard, 0, 0);
            }
            finally
            {
                FowField("mLotCurrent").SetValue(s, lot0); FowField("mRoomId").SetValue(s, room0); FowField("mLevel").SetValue(s, level0);
                s.SetPosition(from);
                foreach (GameObject o in made) o.Destroy();
            }
            would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err;
            string yes = new string('1', n), no = new string('0', n);
            bool ctl = room == yes && yardSay == no && ownSay == yes && away == no;
            string v = err > 0 || !ctl ? "NOBUG" : would >= n && fix == 0 && open == no ? "BROKEN" : fix >= n && would == 0 && open == yes ? "FIXED" : "NOBUG";
            r["line"] = "outdoorwatch force (switch " + (ModOn("outdoorwatch") == true ? "on" : "off") + "), 1 = allowed, in the order " + string.Join(", ", kFowName) + ": outdoors on a public lot " + open
                + "; controls: indoors there " + room + ", a neighbour's yard " + yardSay + ", own lot " + ownSay + ", public lot asked from elsewhere " + away + "; control " + (ctl ? "ok" : "failed")
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        // The Sim stands at `at` on `stand`; EA's lot test for `ask`, one digit per order.
        static string FowAsk(Sim s, InteractionObjectPair[] p, List<GameObject> made, Lot stand, Lot ask, Vector3 at, int room, int level)
        {
            List<GameObject> all = new List<GameObject>(made); all.Add(s);
            foreach (GameObject o in all)
            {
                o.SetPosition(at);
                FowField("mLotCurrent").SetValue(o, stand); FowField("mRoomId").SetValue(o, room); FowField("mLevel").SetValue(o, level);
            }
            string say = "";
            foreach (InteractionObjectPair q in p) say += s.Autonomy.CheckAvailabilityOnLot(q, ask, true) ? "1" : "0";
            return say;
        }

        static bool FowOpen(Lot l, out Vector3 at)
        {
            at = l.EntryPoint();
            for (int i = 0; i < 20; i++)
            {
                if (LotManager.GetLotAtPoint(at) == l && World.IsPositionOutside(at)) return true;
                at = l.GetRandomPosition(false, true);
            }
            return false;
        }

        // Something that stands in a room this Sim may enter.
        static GameObject FowRoom(Sim s, Lot l)
        {
            foreach (GameObject o in l.GetObjects<GameObject>())
                if (!(o is Sim) && o.RoomId > 0 && o.Level == 0 && o.Parent == null && !World.IsPositionOutside(o.Position) && s.IsAllowedInRoom(l.LotId, o.RoomId)) return o;
            return null;
        }

        static FieldInfo FowField(string n) { return typeof(GameObject).GetField(n, kFowAll); }
        static Type FowType(string n)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType(n, false); if (t != null) return t; }
            return null;
        }
    }
}
