using System;
using System.IO;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of TripCoupon.cs (docs/12647). Real: shop coupons of this town, EA's export into a real stream and its import. Forced, all within one
    // step and put back: the world the game believes to be in (EA's CheatOverrideCurrentWorld), the "on the way home" mark, and a shop id that is no shop
    // here (the id of another object, as a home shop's id is abroad). No trip is made.
    public static partial class Fixes
    {
        // The coupon after an import in that world: "kept" (runs on, and has a shop when it is home), "lost" (EA's no = Inventory.ImportContent destroys it).
        static string TcpTry(MemoryStream data, Coupon.CouponType kind, WorldName world, WorldType from)
        {
            WorldName wasWorld = GameUtils.CheatOverrideCurrentWorld;
            WorldType wasFrom = GameStates.ReturningFromWorld;
            Coupon to = Coupon.Create(kind);
            if (to == null) return "no coupon";
            try
            {
                GameUtils.CheatOverrideCurrentWorld = world;
                GameStates.ReturningFromWorld = from;
                if (!PackIn(to, data)) return "lost";
                if (to.GetTimeLeft((AlarmHandle)sTcpAlarm.GetValue(to), TimeUnit.Minutes) <= 0f) return "no time left";
                return world != WorldName.Undefined || to.Location is ShoppingRabbitHole ? "kept" : "no shop";
            }
            finally
            {
                GameUtils.CheatOverrideCurrentWorld = wasWorld;
                GameStates.ReturningFromWorld = wasFrom;
                to.Destroy();
            }
        }
        static string TcpForce()
        {
            if (GameUtils.IsAnyTravelBasedWorld() || GameStates.ReturningFromWorld != WorldType.Undefined) return "not in a home town; verdict: SETUP";
            Coupon.CouponType kind = Coupon.CouponType.BookStore;
            Coupon a = Coupon.Create(kind);
            if (a == null) a = Coupon.Create(kind = Coupon.CouponType.GroceryStore);
            if (a == null) return "no bookstore or grocery in this town; verdict: SETUP";
            try
            {
                string same = TcpTry(PackOut(a), kind, WorldName.Undefined, WorldType.Undefined);  // its shop is here
                sTcpShop.SetValue(a, null);
                typeof(Coupon).GetField("mLocationId", kInstAll).SetValue(a, a.ObjectId.Value);
                MemoryStream data = PackOut(a);
                string china = TcpTry(data, kind, WorldName.China, WorldType.Undefined), move = TcpTry(data, kind, WorldName.Undefined, WorldType.Undefined);
                string uni = TcpTry(data, kind, WorldName.University, WorldType.Undefined), future = TcpTry(data, kind, WorldName.FutureWorld, WorldType.Undefined);
                string home = TcpTry(data, kind, WorldName.Undefined, WorldType.University);
                string line = "shop here: " + same + ", China: " + china + ", no trip: " + move + ", university: " + uni + ", future: " + future + ", way home: " + home;
                if (same != "kept" || china != "kept" || move != "lost") return line + "; verdict: SETUP";
                return line + "; verdict: " + (uni == "kept" && future == "kept" && home == "kept" ? "FIXED" : uni == "lost" && future == "lost" && home == "lost" ? "BROKEN" : "WRONG");
            }
            finally { a.Destroy(); }
        }

        public static object TripCouponCheck(string what)
        {
            string line = "tripcoupon " + what + " (switch " + (ShortcutOn("tripcoupon") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kTcpWould + "=" + c[kTcpWould] + ", done " + (kTcpWould + 1) + "=" + c[kTcpWould + 1] + ", errors " + (kTcpWould + 2) + "=" + c[kTcpWould + 2];
                else
                {
                    for (int i = 0; i < 4; i++) c[kTcpWould + i] = 0;
                    line += TcpForce();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
