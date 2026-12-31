// docs/12392 section 3: when a role Sim, a deer or a raccoon may lose its body (pure; game side in CloudedOtherSimsRole.cs).
namespace Ts3Fixes
{
    public static class OtherSimsRoleCore
    {
        public const double kStartMarginMin = 60;   // the fade must be over before EA's StartRole alarm runs

        // People with a job. null = leave (body only: role, job, home and description stay), else the reason of the hold.
        // startInMin: sim-minutes to the next role start, negative = none known.
        public static string Staff(bool roleKept, bool startSafe, bool inHours, bool active, double startInMin, bool giverOk,
                                   bool agesOut, bool itemsLost, bool busy, bool birthday)
        {
            if (!roleKept) return "role type";
            if (!startSafe) return "role start not hooked";
            if (inHours) return "role hours";
            if (active) return "role still active";
            if (startInMin < 0) return "role start unknown";
            if (startInMin < kStartMarginMin) return "role starts soon";
            if (!giverOk) return "giver not in world";
            if (agesOut) return "would age out of the role";
            if (itemsLost) return "carries items";
            if (busy) return "with the player";
            if (birthday) return "birthday running";
            return null;
        }

        // Deer and raccoon: null = end the role. EA's NPCAnimal.EndRole sends the body away only while the role is active.
        public static string Animal(bool startSafe, bool active, bool busy, bool birthday)
        {
            if (!startSafe) return "role start not hooked";
            if (!active) return "role not active, body would stay";
            if (busy) return "with the player";
            if (birthday) return "birthday running";
            return null;
        }

        // Items EA's Sim.AddInitialObjects gives every new body again. Any other item is kUnknown.
        public const int kUnknown = 0, kPhone = 1, kWand = 2, kAxe = 3, kDiploma = 4, kFruit = 5, kUfo = 6, kLaptop = 7, kStereo = 8,
                         kBasket = 9, kJournal = 10, kItemKinds = 11;

        public class ItemFacts
        {
            public bool Pet, ChildOrAbove, ChildOrBelow, TeenOrAbove, TeenOrBelow, Human, Ep3, Ep7, DiplomaEp, UfoEp, Witch, Vampire, Alien,
                        Graduated, AxeService, ComputerTrait, StereoTrait, OutdoorTrait, PicnicTrait, MedicalJob;
            public int FruitCount;
        }

        // how many of each kind EA gives this Sim now (grant condition and count)
        public static int[] Given(ItemFacts f)
        {
            int[] a = new int[kItemKinds];
            a[kPhone] = !f.Pet && f.ChildOrAbove ? 1 : 0;
            a[kWand] = f.Ep7 && f.Witch && f.TeenOrAbove && !f.Pet ? 1 : 0;
            a[kAxe] = f.AxeService ? 1 : 0;
            a[kDiploma] = f.Human && f.Graduated && f.DiplomaEp ? 1 : 0;
            a[kFruit] = f.Ep3 && f.Vampire && !f.TeenOrBelow ? f.FruitCount : 0;
            a[kUfo] = f.UfoEp && f.Alien ? 1 : 0;
            a[kLaptop] = !f.ChildOrBelow && f.ComputerTrait ? 1 : 0;
            a[kStereo] = !f.ChildOrBelow && f.StereoTrait ? 1 : 0;
            a[kBasket] = !f.ChildOrBelow && f.OutdoorTrait && f.PicnicTrait ? 1 : 0;
            a[kJournal] = f.MedicalJob ? 1 : 0;
            return a;
        }

        // true = every item comes back with the next body. One kind per item; null, unknown or one too many = hold.
        public static bool GivenAgain(int[] items, int[] given)
        {
            if (items == null || given == null) return false;
            int[] seen = new int[kItemKinds];
            foreach (int k in items)
            {
                if (k <= kUnknown || k >= kItemKinds) return false;
                if (++seen[k] > given[k]) return false;
            }
            return true;
        }

        // sim-minutes from now (hour of day) to the next daily start; start == end has no alarm in EA's Role.SetupAlarms
        public static double StartIn(float now, float[] start, float[] end)
        {
            double best = -1;
            for (int i = 0; start != null && end != null && i < start.Length && i < end.Length; i++)
            {
                if (start[i] == end[i]) continue;
                double m = (start[i] - now) * 60.0;
                if (m < 0) m += 1440;
                if (best < 0 || m < best) best = m;
            }
            return best;
        }
    }
}
