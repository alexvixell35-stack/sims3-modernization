using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // copcarrider (docs/12624), ON by default (EA bug fix). No tuning change, nothing new in a save.
    // SimArrestSituation.Dispose and CaughtSituation.Dispose remove the police car (CopCar.Destroy). GameObject.Destroy also destroys whatever
    // sits in the car's slots, and the seats are slots: when the situation ends early (the officer is reset or removed on the way), the arrested
    // Sim is destroyed with the car. FreeVacationPickupSituation.Dispose lets its passengers out first; so do we, here.
    // The driver's seat stays EA's.
    // PoliceSituation.CleanUp does the same to teens on their way home (BringTeensHome): only PoliceSituation.Teens get out. A caught burglar leaves with
    // the car on purpose and stays in it. BringTeensHome.OnRouted also destroys the car (home across water), but there nobody ever got in: all teleport.
    public static partial class Fixes
    {
        const int kCcrWould = 121050;  // arrested Sims and teens still seated when the car goes (off) / let out (on) / errors

        static void ApplyCopCarRider()
        {
            Patch(typeof(SimArrestSituation), "Dispose", Type.EmptyTypes, typeof(CcrArrestHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(CaughtSituation), "Dispose", Type.EmptyTypes, typeof(CcrCaughtHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(PoliceSituation), "CleanUp", Type.EmptyTypes, typeof(CcrPoliceHook), "CleanUpHook", "CleanUpOrig");
            AppliedLog().Add("copcarrider: an arrested Sim, and a teen the police bring home, gets out before the police car is removed (docs/12624)");
        }

        public class CcrArrestHook
        {
            public void DisposeHook()
            {
                CcrLetOut(((SimArrestSituation)(object)this).CopCar, null);
                DisposeOrig();
            }
            public void DisposeOrig() { }
        }
        public class CcrCaughtHook
        {
            public void DisposeHook()
            {
                CcrLetOut(((CaughtSituation)(object)this).CopCar, null);
                DisposeOrig();
            }
            public void DisposeOrig() { }
        }

        public class CcrPoliceHook
        {
            public void CleanUpHook()
            {
                PoliceSituation p = (PoliceSituation)(object)this;
                if (p.Teens != null && p.Teens.Count > 0) CcrLetOut(p.PoliceCar, p.Teens);
                CleanUpOrig();
            }
            public void CleanUpOrig() { } // receives PoliceSituation.CleanUp's original body
        }

        // only: the passengers who may get out (null = all)
        static void CcrLetOut(CarService car, List<Sim> only)
        {
            try
            {
                if (car == null || car.HasBeenDestroyed) return;
                bool on = ShortcutOn("copcarrider");
                foreach (Sim s in car.Passengers)
                {
                    if (s == null || s.HasBeenDestroyed || s == car.Driver || (only != null && !only.Contains(s))) continue;
                    PatchCounters()[on ? kCcrWould + 1 : kCcrWould]++;
                    if (!on) continue;
                    car.GetOut(s, true);
                    if (s.Parent == car) s.UnParent();
                    s.SetObjectToReset();  // ends the wait in the car, as EA's vacation pickup does
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCcrWould + 2]++; }
        }
    }
}
