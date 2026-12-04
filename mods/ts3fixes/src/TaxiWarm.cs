using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // taxiwarm (docs/910 §2, default off). [verified decompiled, measured docs/890 §3]
    // EA's NpcDriversManager.CreateNpcDriver hands out the top description of the driver kind's pool when it has no Sim;
    // otherwise it builds a new driver description (Service.CreateSimDescription, names, the uniform outfit through
    // OutfitUtils.ApplyUniformToOutfit) before it instantiates the Sim. The build costs ~0.55 s in one sim frame
    // (docs/890 s901/s902: 5 x 558 ms, 5 x 570 ms per 21-min storm), the reuse ~13 ms. A new game from a world file starts
    // with an empty taxi pool; EA grows it one 0.55 s build at a time, inside the get-in of the first taxi rides, until it
    // holds as many drivers as taxis on the road at once. The pool is saved with CarNpcManager, so a saved game keeps it.
    // With the switch on, at world load (World.OnWorldLoadFinished, under the loading screen) the taxi pool is topped up
    // to kTaxiWarmCount free descriptions with EA's own calls: CreateNpcDriver(Taxi) as often as needed, then
    // ReleaseNpcDriver + Destroy for each driver, the order EA's DriveOffscreenAndRelease / Car.OnRemoveSimFromVehicle use
    // after a ride. The pool then holds exactly what EA leaves after that many rides; later rides pop those descriptions
    // as EA does. Same driver kind, same uniform, a random YA as EA's; no car is made, nothing enters the world.
    // A load whose pool already has that many free descriptions on top (every load of a save that had taxi rides) does
    // nothing. Household Sims are never touched.
    // Counters: [5880] loads topped up, [5881] descriptions built at load, [5882] microseconds at load, [5883] errors;
    // in play, every NpcDriversManager.CreateNpcDriver (NpcDriverPoolHook, both arms): [5884] calls, [5885] calls that
    // found no free description on top (EA builds a new driver), [5886] their microseconds, [5887] the largest of them
    // (us), [5888] microseconds of the calls that reused a description; [5889] spare.
    public static partial class Fixes
    {
        static readonly int kSwTaxiWarm = SwSlot("taxiwarm");
        static bool sTwWarming;
        static StopWatch sTwWatch;

        static void ApplyTaxiWarm()
        {
            World.OnWorldLoadFinishedEventHandler += delegate { try { if (SwOn(kSwTaxiWarm)) TwTopUp(); } catch (Exception) { PatchCounters()[5883]++; } };
        }

        static uint TwNow()
        {
            if (sTwWatch == null) { sTwWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); if (sTwWatch != null) sTwWatch.Start(); }
            return sTwWatch == null ? 0 : sTwWatch.GetElapsedTime();
        }

        // free descriptions on top of the pool, the ones EA's CreateNpcDriver would hand out one after another
        internal static int TwFreeOnTop(Stack<SimDescription> pool)
        {
            int n = 0;
            if (pool == null) return 0;
            foreach (SimDescription d in pool)  // Stack enumerates from the top
            {
                if (d == null || d.CreatedSim != null || NdBad(d)) break;
                n++;
            }
            return n;
        }

        static void TwTopUp()
        {
            CarNpcManager cm = CarNpcManager.Singleton;
            NpcDriversManager m = cm != null ? cm.NpcDriversManager : null;
            if (m == null) return;
            const NpcDriversManager.NpcDrivers taxi = NpcDriversManager.NpcDrivers.Taxi;
            int free = TwFreeOnTop(NdPool(m, taxi));
            int want = SmoothCore.TaxiTake(free, Instantiator.kTaxiWarmCount);
            if (want == 0) return;
            int[] c = PatchCounters();
            uint t0 = TwNow();
            List<Sim> made = new List<Sim>(want);
            sTwWarming = true;
            try
            {
                // want drivers out of the pool at once: the first `free` reuse the pooled descriptions, the rest are new
                for (int i = 0; i < want; i++)
                {
                    Sim s = m.CreateNpcDriver(taxi);
                    if (s == null) break;
                    made.Add(s);
                }
            }
            catch (Exception) { c[5883]++; }
            finally
            {
                // EA's order after a ride: description back on the pool, then the driver Sim destroyed
                for (int i = made.Count - 1; i >= 0; i--)
                {
                    try { m.ReleaseNpcDriver(made[i]); made[i].Destroy(); }
                    catch (Exception) { c[5883]++; }
                }
                sTwWarming = false;
            }
            int built = SmoothCore.TaxiBuilt(made.Count, free);
            uint us = unchecked(TwNow() - t0);
            c[5880]++;
            c[5881] += built;
            c[5882] += (int)us;
            ShortcutLog("taxiwarm: taxi pool " + free + " -> " + TwFreeOnTop(NdPool(m, taxi)) + " free descriptions, " + built + " built in " + (us / 1000) + " ms at world load");
        }

        // From NpcDriverPoolHook.CreateHook around EA's call: what a driver costs in play (both arms). TwStart before EA's call
        // (-1 = not measured: a load-time top-up), TwEnd after it.
        internal static long TwStart(Stack<SimDescription> pool)
        {
            if (sTwWarming) return -1;
            bool reuse = pool != null && pool.Count > 0 && pool.Peek() != null && pool.Peek().CreatedSim == null;
            return ((long)TwNow() << 1) | (reuse ? 1L : 0L);
        }

        internal static void TwEnd(long start)
        {
            if (start < 0) return;
            int us = (int)unchecked(TwNow() - (uint)(start >> 1));
            int[] c = PatchCounters();
            c[5884]++;
            if ((start & 1) != 0) c[5888] += us;
            else
            {
                c[5885]++;
                c[5886] += us;
                if (us > c[5887]) c[5887] = us;
            }
        }
    }
}
