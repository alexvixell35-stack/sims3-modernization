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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Lighting;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of MusicEnd.cs (docs/12673). Real: EA's players, potions, torches, spirits and their own code. Forced: the moment a time is over or a
    // song ends, the place of the potions, and what a load leaves behind (no real save and load). Test game only, never saved.
    public static partial class Fixes
    {
        delegate bool MeRun();
        delegate bool MePlay(bool custom, bool autonomous);
        delegate void MeSongEnd(uint sound, ulong id, uint reason);
        delegate bool MeTest(Sim a, PortableMp3Player p, bool auto, ref GreyedOutTooltipCallback why);
        delegate string MeStep(string what, Sim me);

        static readonly List<GameObject> sMeMade = new List<GameObject>();
        static readonly List<InteractionInstance> sMeAsked = new List<InteractionInstance>();
        static PortableMp3Player sMePlayer;
        static Sim sMeGuest;
        static Vector3 sMeSpot;
        static List<Potion> sMeHad;
        static string sMeText = "";

        static Sim sMeWho;
        static bool sMeStill;  // her autonomy is off for the test

        // The selected Sim, or a grown one of the household when a child is selected. The same one until "clean".
        static Sim MeWho()
        {
            if (sMeWho != null && !sMeWho.HasBeenDestroyed) return sMeWho;
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return a;
            sMeWho = a.IsHuman && a.SimDescription.TeenOrAbove ? a : null;
            if (sMeWho == null)
                foreach (Sim s in a.Household.Sims)
                    if (s != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == s.LotHome) { sMeWho = s; break; }
            return sMeWho;
        }

        static object MeCheck(string sw, string what, int slot, MeStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = MeWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") 
                {
                    line += MeClean(me);
                    if (sMeStill && me != null && !me.HasBeenDestroyed) me.Autonomy.DecrementAutonomyDisabled();
                    sMeStill = false;
                    sMeWho = null;
                }
                else if (me == null || me.LotHome == null || !me.SimDescription.TeenOrAbove || !me.IsHuman) line += "no grown Sim of the family at home; verdict: SETUP";
                else line += step(what, me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void MeZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }

        static string MeClean(Sim me)
        {
            foreach (GameObject o in sMeMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            int n = sMeMade.Count;
            if (sMeHad != null && me != null)
                foreach (Potion p in me.Inventory.FindAll<Potion>(false))
                    if (p.IsMixedDrink && !p.HasBeenDestroyed && !sMeHad.Contains(p)) { p.Destroy(); n++; }
            sMeHad = null;
            sMeMade.Clear();
            sMeAsked.Clear();
            if (sMeGuest != null && !sMeGuest.HasBeenDestroyed) sMeGuest.Destroy();
            sMeGuest = null;
            sMePlayer = null;
            if (me != null && me.BuffManager != null) me.BuffManager.RemoveElement(BuffNames.EnjoyingMusic);
            return "objects taken away " + n;
        }

        // A player like the bought one, which stays where it is.
        static PortableMp3Player MePlayerLike()
        {
            foreach (PortableMp3Player p in Sims3.Gameplay.Queries.GetObjects<PortableMp3Player>())
            {
                if (sMeMade.Contains(p)) continue;
                PortableMp3Player n = GlobalFunctions.CreateObjectOutOfWorld(p.GetResourceKey()) as PortableMp3Player;
                if (n != null) sMeMade.Add(n);
                return n;
            }
            return null;
        }

        static InteractionInstance MeMake(Type t, IGameObject target, Sim a, bool auto)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            return d.CreateInstance(target, a, new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), auto, true);
        }

        static void MeInventoryRun(Type t, IGameObject target, Sim a)
        {
            ((MeRun)Bind(typeof(MeRun), MeMake(t, target, a, false), t.GetMethod("RunFromInventory", kInstAll)))();
        }

        static MethodInfo MeOf(string name) { return typeof(PortableMp3Player).GetMethod(name, kInstAll); }
        static bool MePlayNow(PortableMp3Player p, bool custom, bool auto) { return ((MePlay)Bind(typeof(MePlay), p, MeOf("SelectSongAndPlayMusic")))(custom, auto); }
        static uint MeNumber(PortableMp3Player p) { object s = sMeSong.GetValue(p); return s == null ? 0u : (uint)sMeNumber.GetValue(s); }

        // The call the game makes when a song is over. Gives the number of the song, which really still plays.
        static uint MeSongOver(PortableMp3Player p)
        {
            uint h = MeNumber(p);
            ((MeSongEnd)Bind(typeof(MeSongEnd), p, MeOf("SongComplete")))(h, 0ul, 0u);
            return h;
        }

        static void MeAway(PortableMp3Player p, Sim me, uint song)
        {
            p.Destroy();
            if (song != 0) Audio.StopObjectSound(me.ObjectId, song);
        }

        static bool[] sMeNow;

        // Song held, plays, moodlet, can be started again; the last says whether the fix was on.
        static bool[] MeState(PortableMp3Player p, Sim me)
        {
            Type t = typeof(PortableMp3Player).GetNestedType("ListenToMusicInInventory", kMeNest);
            DiagLine("mp3end menu: listener " + (typeof(PortableMp3Player).GetField("mCurrentListener", kInstAll).GetValue(p) != null) + ", swims " + (me.Posture is Sims3.Gameplay.Pools.SwimmingInPool) + ", asleep " + me.IsSleeping + ", talks " + me.IsSocializing + ", at work " + (me.Occupation != null && me.Occupation.IsAtWork) + ", gone " + p.HasBeenDestroyed + ", in the pocket " + p.InInventory + ", in use " + p.InUse);
            return new bool[] { sMeSong.GetValue(p) != null, (bool)sMeOn.GetValue(p), me.BuffManager.HasElement(BuffNames.EnjoyingMusic), MeMake(t, p, me, false).Test(), ShortcutOn("mp3end") };
        }

        static string MeEndStep(string what, Sim me)
        {
            if (what == "look")
            {
                // Three moments: in one and the same the game starts only about eight songs, later ones stay silent.
                if (sMePart == 0) return "nothing was set up; verdict: SETUP";
                if (sMePart == 1) { sMePart = 2; return MeEndLoad(me); }
                if (sMePart == 2)
                {
                    me.InteractionQueue.CancelAllInteractions();
                    if (me.IsSocializing || me.IsSleeping) return "she talks or sleeps, the menu entry would be refused; verdict: SETUP";
                    sMePart = 3;
                    return MeEndTime(me);
                }
                PortableMp3Player p = sMePlayer;
                if (p == null) return "no player; verdict: SETUP";
                if (sMeNow == null || sMeNow[4]) sMeNow = MeState(p, me);  // switch off: as it was right after the timer, before a talk could stop the player
                bool song = sMeNow[0], plays = sMeNow[1], mood = sMeNow[2], menu = sMeNow[3];
                if (song && !mood) return "the music is being stopped; verdict: SETUP";
                bool bad = song && !plays && mood && !menu, good = !song && !plays && !mood && menu;
                bool bad0 = sMeText.IndexOf("later 1") >= 0 && sMeText.IndexOf("Random False") >= 0 && sMeText.IndexOf("Stop False") >= 0 && sMeText.IndexOf("song after a load False") >= 0 && sMeText.IndexOf("right after a load False") >= 0, good0 = sMeText.IndexOf("later 0") >= 0 && sMeText.IndexOf("Random True") >= 0 && sMeText.IndexOf("Stop True") >= 0 && sMeText.IndexOf("song after a load True") >= 0 && sMeText.IndexOf("right after a load True") >= 0;
                return sMeText + "time over: song still held " + song + ", moodlet " + mood + ", can be started again " + menu + "; verdict: " + (bad && bad0 ? "BROKEN" : good && good0 ? "FIXED" : "WRONG");
            }
            MeClean(me);
            MeZero(kMeEnd);
            sMePart = 0;
            sMeNow = null;
            if (!sMeStill) { me.Autonomy.IncrementAutonomyDisabled(); sMeStill = true; }
            me.InteractionQueue.CancelAllInteractions();
            PortableMp3Player a = MePlayerLike(), b = MePlayerLike(), r = MePlayerLike(), q = MePlayerLike(), d = MePlayerLike(), f = MePlayerLike();
            if (a == null || b == null || r == null || q == null || d == null || f == null) return "no MP3 player in this world; verdict: SETUP";
            if (!me.Inventory.TryToAdd(a) || !me.Inventory.TryToAdd(b) || !me.Inventory.TryToAdd(r) || !me.Inventory.TryToAdd(q) || !me.Inventory.TryToAdd(d) || !me.Inventory.TryToAdd(f)) return "no room in the inventory; verdict: SETUP";
            // an old end time, then music the player chose
            a.StartAutonomyPlay();
            int before = MeEndAlarms(a, false);
            MePlayNow(a, true, false);
            int after = MeEndAlarms(a, false);
            // Random pressed in the minute between two songs
            MePlayNow(r, false, true);
            uint rest = MeSongOver(r);
            bool waits = r.mRepeatSongAlarm != AlarmHandle.kInvalidHandle;
            object old = sMeSong.GetValue(r);
            MeInventoryRun(typeof(PortableMp3Player).GetNestedType("SetRandom", kMeNest), r, me);
            bool goes = !object.ReferenceEquals(sMeSong.GetValue(r), old) || r.mRepeatSongAlarm != AlarmHandle.kInvalidHandle;
            a.Destroy();
            MeAway(r, me, rest);
            // Stop pressed in that minute, then a new song. While the game thinks that the song still plays, Stop would wait here: not done then.
            MePlayNow(q, false, true);
            rest = MeSongOver(q);
            bool again = false, sounds = rest != 0;
            if (!q.IsPlaying())
            {
                old = sMeSong.GetValue(q);
                q.StopMusic();
                bool gone = sMeSong.GetValue(q) == null;
                MePlayNow(q, false, true);
                again = gone && q.IsPlaying() && !object.ReferenceEquals(sMeSong.GetValue(q), old) && MeNumber(q) != rest;
            }
            MeAway(q, me, rest);
            sMeB = b; sMeD = d; sMeF = f;
            sMePart = 1;
            sMeText = "end alarms first " + before + ", later " + after + ", next song waits " + waits + ", goes on after Random " + goes + ", starts again after Stop " + again;
            return "ready " + (before == 1 && waits && sounds);
        }

        static PortableMp3Player sMeB, sMeD, sMeF;
        static int sMePart;

        static string MeEndLoad(Sim me)
        {
            PortableMp3Player d = sMeD, f = sMeF;
            uint rest;
            object old;
            // a load: the game's own step starts the saved song again, without its call; then our step of a minute later
            MePlayNow(d, false, true);
            rest = MeNumber(d);
            ((Sound)sMeSong.GetValue(d)).PersistPostLoad();
            MePlayNow(f, false, true);
            uint restF = MeNumber(f);
            ((Sound)sMeSong.GetValue(f)).PersistPostLoad();
            object oldF = sMeSong.GetValue(f);
            MeMusicLook();
            // Stop pressed before that minute is over, then a new song. Called by itself first: while the game thinks that the song plays, Stop would wait here.
            bool early = false, starts = restF != 0;
            string load = "restarted " + (MeNumber(d) != 0 && MeNumber(d) != rest) + "/" + (MeNumber(f) != 0 && MeNumber(f) != restF) + ", noted " + sMeLate.Count;
            MeGiveUp(f);
            load += ", let go " + !f.IsPlaying();
            if (!f.IsPlaying())
            {
                f.StopMusic();
                bool gone = sMeSong.GetValue(f) == null;
                MePlayNow(f, false, true);
                load += ", stopped " + gone + ", song made " + (sMeSong.GetValue(f) != null) + ", sounds " + (MeNumber(f) != 0);
                early = gone && f.IsPlaying() && !object.ReferenceEquals(sMeSong.GetValue(f), oldF);
            }
            old = sMeSong.GetValue(d);
            MeMusicLate();
            load += "; a minute later noted " + sMeLate.Count + ", song new " + !object.ReferenceEquals(sMeSong.GetValue(d), old) + ", sounds " + (MeNumber(d) != 0) + ", plays " + sMeOn.GetValue(d) + ", songs known " + Jukebox.SongData.sAllSongs.Count;
            DiagLine("mp3end after a load: " + load);
            bool next = d.IsPlaying() && !object.ReferenceEquals(sMeSong.GetValue(d), old);
            MeAway(d, me, rest);
            MeAway(f, me, restF);
            if (!starts) return "the game started no sound; verdict: SETUP";
            sMeText += ", next song after a load " + next + ", Stop right after a load " + early + "; ";
            return "the two songs after a load are done; verdict: SETUP";
        }

        static string MeEndTime(Sim me)
        {
            PortableMp3Player b = sMeB;
            // his own time is over
            MePlayNow(b, false, true);
            b.StartAutonomyPlay();
            sMePlayer = b;
            bool on = (bool)sMeOn.GetValue(b), mood0 = me.BuffManager.HasElement(BuffNames.EnjoyingMusic);
            b.EndAutonomyPlay();
            sMeNow = MeState(b, me);
            return "the time is over" + (on && mood0 ? "" : ", but the music had not begun") + "; verdict: SETUP";
        }

        static string MeGuestStep(string what, Sim me)
        {
            if (what == "make")
            {
                MeClean(me);
                PortableMp3Player p = MePlayerLike();
                if (p == null) return "no MP3 player in this world";
                Vector3 pos = me.LotHome.GetRandomPosition(false, true), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(p, ref pos, ref fwd)) return "no room for the player on the lot";
                p.SetPosition(pos);
                p.SetForward(fwd);
                p.AddToWorld();
                if (PizzaDelivery.Instance == null) return "no pizza service";
                sMeGuest = PizzaDelivery.Instance.CreateNpcSim(Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), me.Position);
                if (sMeGuest != null) sMeGuest.Autonomy.IncrementAutonomyDisabled();
                sMePlayer = p;
                return "ready " + (sMeGuest != null && p.LotCurrent == me.LotHome);
            }
            PortableMp3Player m = sMePlayer;
            if (m == null || sMeGuest == null) return "nothing was set up; verdict: SETUP";
            if (what == "start")
            {
                MeZero(kMeGuest);
                Type t = typeof(PortableMp3Player.ListenToMusic), d = t.GetNestedType("Definition", kMeNest);
                MeTest test = (MeTest)Bind(typeof(MeTest), PortableMp3Player.ListenToMusic.Singleton, d.GetMethod("Test", kInstAll, null, new Type[] { typeof(Sim), typeof(PortableMp3Player), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));
                GreyedOutTooltipCallback why = null;
                bool guest = test(sMeGuest, m, true, ref why), order = test(sMeGuest, m, false, ref why), own = test(me, m, true, ref why);
                sMeText = "a guest by herself " + guest + ", a guest on order " + order + ", a family Sim by himself " + own + "; ";
                me.InteractionQueue.CancelAllInteractions();
                InteractionInstance i = MeMake(t, m, me, true);
                return "asked " + (i.Autonomous && me.InteractionQueue.Add(i));
            }
            bool plays = (bool)sMeOn.GetValue(m) && me.Inventory.Contains(m);
            if (!plays) return "the family Sim does not listen yet; verdict: SETUP";
            int n = MeEndAlarms(m, false);
            bool others = sMeText.IndexOf("order True") >= 0 && sMeText.IndexOf("himself True") >= 0, g = sMeText.IndexOf("herself True") >= 0;
            return sMeText + "picked up and playing True, end alarms " + n + "; verdict: " + (others && g && n == 0 ? "BROKEN" : others && !g && n == 1 ? "FIXED" : "WRONG");
        }

        // A place the Sim cannot walk to.
        static bool MeNoWay(Sim me, out Vector3 spot)
        {
            spot = me.Position;
            for (int i = 0; i < 40; i++)
            {
                double w = i * 0.785398;
                float far = 100f + 60f * (i / 8);
                Vector3 v = new Vector3(me.Position.x + far * (float)Math.Cos(w), 0f, me.Position.z + far * (float)Math.Sin(w));
                v.y = World.GetTerrainHeight(v.x, v.z);
                Route r = me.CreateRoute();
                if (r.PlanToPointRadialRange(v, 0.3f, 3f).Succeeded()) continue;
                spot = v;
                return true;
            }
            return false;
        }

        static string MeWalkStep(string what, Sim me)
        {
            string[] names = { "ThrowPotion", "MixPotionIntoDrink", "DrinkMysteriousDrink" };
            if (what == "look")
            {
                if (sMeAsked.Count != 3 || sMeMade.Count < 3) return "nothing was set up; verdict: SETUP";
                foreach (InteractionInstance i in sMeAsked) if (me.InteractionQueue.HasInteraction(i)) return "the Sim is still at it; verdict: SETUP";
                int left = 0;
                for (int n = 0; n < 3; n++)
                {
                    GameObject o = sMeMade[n];
                    if (GameObject.GetObject(o.ObjectId) != null && !o.HasBeenDestroyed && (o.Position - sMeSpot).Length() < 6f) left++;
                }
                int back = PatchCounters()[kMeWalk + 1], used = PatchCounters()[kMeWalk];
                return "no way to 3 potions: still there " + left + ", used from afar " + used + ", gave up " + back + "; verdict: " + (left == 0 && used > 0 ? "BROKEN" : left == 3 && back == 3 ? "FIXED" : "WRONG");
            }
            MeClean(me);
            MeZero(kMeWalk);
            if (!MeNoWay(me, out sMeSpot)) return "every place can be reached";
            Skill logic = me.SkillManager.AddElement(SkillNames.Logic);
            if (logic != null && logic.SkillLevel < 5) logic.ForceSkillLevelUp(5);
            me.InteractionQueue.CancelAllInteractions();
            sMeHad = me.Inventory.FindAll<Potion>(false);
            bool ready = true;
            for (int n = 0; n < 3; n++)
            {
                Potion p = GlobalFunctions.CreateObjectOutOfWorld("potionStinkJuice", ProductVersion.EP4) as Potion;
                if (p == null) return "no potion in this game";
                sMeMade.Add(p);
                if (n == 2) p.ConvertIntoMixedDrink();
                p.SetPosition(new Vector3(sMeSpot.x + n, sMeSpot.y, sMeSpot.z));
                p.AddToWorld();
                InteractionInstance i = MeMake(typeof(Potion).GetNestedType(names[n], kMeNest), p, me, false);
                sMeAsked.Add(i);
                ready &= i.Test() && me.InteractionQueue.Add(i);
            }
            return "ready " + ready;
        }

        static string MeTorchStep(string what, Sim me)
        {
            if (what == "make")
            {
                MeClean(me);
                LightFloorTorch like = null;
                foreach (LightFloorTorch f in Sims3.Gameplay.Queries.GetObjects<LightFloorTorch>()) { like = f; break; }
                if (like == null) return "no floor torch in this world";
                // the looks of the floor torch for all of them; the class is the game's own. The last one is a floor torch that is off.
                for (int n = 0; n < 4; n++)
                {
                    Type t = n == 3 ? typeof(LightFloorTorch) : sMeTorch[n];
                    LightGameObject l = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey(), t.FullName, null) as LightGameObject;
                    if (l == null || !t.IsInstanceOfType(l)) return "no " + t.Name + " could be made";
                    sMeMade.Add(l);
                    Vector3 pos = me.LotHome.GetRandomPosition(false, true), fwd = Vector3.UnitZ;
                    GlobalFunctions.FindGoodLocationNearby(l, ref pos, ref fwd);
                    l.SetPosition(pos);
                    l.AddToWorld();
                }
                return "ready True";
            }
            if (sMeMade.Count != 4) return "nothing was set up; verdict: SETUP";
            MeZero(kMeTorch);
            string line = "";
            FieldInfo[] loop = new FieldInfo[4];
            uint[] was = new uint[4];
            for (int n = 0; n < 4; n++)
            {
                LightGameObject l = (LightGameObject)sMeMade[n];
                loop[n] = (n == 3 ? typeof(LightFloorTorch) : sMeTorch[n]).GetField("mTorchLoop", kInstAll);
                l.SwitchLight(false, false);
                if (n < 3) l.SwitchLight(true, false);
                was[n] = (uint)loop[n].GetValue(l);
                if (n < 3 && (was[n] == 0 || !l.IsLightOn())) return "the game started no sound for a lit " + sMeTorch[n].Name + "; verdict: SETUP";
                // a load: the sound is gone, its number is still there
                if (n == 0) Audio.StopSound(was[n]); else if (n < 3) Audio.StopObjectSound(l.ObjectId, was[n]);
            }
            MeTorches();
            int again = 0;
            for (int n = 0; n < 3; n++)
            {
                uint now = (uint)loop[n].GetValue(sMeMade[n]);
                bool heard = now != 0 && now != was[n];
                if (heard) again++;
                line += (n == 0 ? "wall " : n == 1 ? ", floor " : ", ceiling ") + heard;
            }
            bool silent = (uint)loop[3].GetValue(sMeMade[3]) == 0;
            foreach (GameObject o in sMeMade) ((LightGameObject)o).SwitchLight(false, false);
            return "new sound after a load: " + line + "; a torch that is off stays silent " + silent + "; verdict: " + (!silent ? "WRONG" : again == 0 ? "BROKEN" : again == 3 ? "FIXED" : "WRONG");
        }

        static int MeTags(Sim me, out int spirits)
        {
            int n = 0;
            spirits = 0;
            foreach (Spirit g in Sims3.Gameplay.Queries.GetObjects<Spirit>()) { spirits++; if (me.MapTagManager.HasTag(g.ObjectId)) n++; }
            return n;
        }

        // What a load does (Sim.PostWorldLoadInit): no list is saved, SetupSelectableSimManagers makes one.
        static bool MeNewTags(Sim me)
        {
            object old = me.MapTagManager;
            me.MapTagManager.ClearMaptags();
            typeof(Sim).GetField("mMapTagManager", kInstAll).SetValue(me, null);
            ((MeVoid)Bind(typeof(MeVoid), me, typeof(Sim).GetMethod("SetupSelectableSimManagers", kInstAll, null, Type.EmptyTypes, null)))();
            return me.MapTagManager != null && !object.ReferenceEquals(me.MapTagManager, old);
        }

        static string MeSpiritStep(string what, Sim me)
        {
            if (what == "make")
            {
                MeClean(me);
                for (int i = 0; i < 2; i++)
                {
                    ISpirit s;
                    if (!SpiritMaker.MakeSpirit(me.LotHome, true, out s) || s == null) return "no spirit could be made";
                    sMeMade.Add((GameObject)s);
                }
                return "ready True";
            }
            if (sMeMade.Count != 2) return "nothing was set up; verdict: SETUP";
            if (me.MapTagManager == null) return "the selected Sim has no map tags; verdict: SETUP";
            foreach (Spirit.SpiritPositioningDevice own in me.Inventory.FindAll<Spirit.SpiritPositioningDevice>(false)) return "the Sim has such a device already; verdict: SETUP";
            GameObject d = GlobalFunctions.CreateObjectOutOfWorld("SpiritPositioningDevice", ProductVersion.EP2) as Spirit.SpiritPositioningDevice;
            if (d == null) d = GlobalFunctions.CreateObjectOutOfWorld(sMeMade[0].GetResourceKey(), typeof(Spirit.SpiritPositioningDevice).FullName, null) as Spirit.SpiritPositioningDevice;
            if (d == null) return "no Spirit Positioning Device could be made; verdict: SETUP";
            sMeMade.Add(d);
            if (!me.Inventory.TryToAdd(d)) return "no room in the inventory; verdict: SETUP";
            Type t = typeof(Spirit.SpiritPositioningDevice).GetNestedType("ToggleStatus", kMeNest);
            MeZero(kMeSpirit);
            int all, first, loaded, reset, off;
            MeInventoryRun(t, d, me);
            first = MeTags(me, out all);
            // a load: the Sim has no list of tags, the device is still on. The game makes the list when the Sim becomes playable.
            bool fresh = MeNewTags(me);
            loaded = MeTags(me, out all);
            me.ResetMapTagManager();
            reset = MeTags(me, out all);
            MeInventoryRun(t, d, me);
            off = MeTags(me, out all);
            fresh &= MeNewTags(me);
            off += MeTags(me, out all);
            bool ok = all >= 2 && first == all && fresh && off == 0;
            return "tags for every spirit: switched on " + (first == all) + ", after a load " + (loaded == all) + ", after a move " + (reset == all) + "; none when switched off " + (off == 0)
                + "; verdict: " + (!ok ? "WRONG" : loaded == 0 && reset == 0 ? "BROKEN" : loaded == all && reset == all ? "FIXED" : "WRONG");
        }

        public static object Mp3EndCheck(string what) { return MeCheck("mp3end", what, kMeEnd, MeEndStep); }
        public static object Mp3GuestCheck(string what) { return MeCheck("mp3guest", what, kMeGuest, MeGuestStep); }
        public static object PotionWalkCheck(string what) { return MeCheck("potionwalk", what, kMeWalk, MeWalkStep); }
        public static object TorchSoundCheck(string what) { return MeCheck("torchsound", what, kMeTorch, MeTorchStep); }
        public static object SpiritLoadCheck(string what) { return MeCheck("spiritload", what, kMeSpirit, MeSpiritStep); }
    }
}
