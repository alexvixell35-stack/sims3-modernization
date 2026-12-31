using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // tripcoupon (docs/12647), ON by default (EA bug). No tuning change, nothing new in a save.
    // A bookstore or grocery coupon knows its shop by the object id of the home world. On arrival EA looks the shop up and accepts a missing one only when
    // GameUtils.IsOnVacation(), which is false at university and in the future: ImportContent returns false and Inventory.ImportContent destroys the coupon.
    // Second gap, on the way home: Coupon.Location abroad may have replaced the id by a shop of that world, which is not found at home.
    // Here: in every travel world the coupon stays, as EA does on vacation. On the way home it takes a shop of its kind, EA's own rule for a lost shop
    // (Coupon.Location). Coupons that ran out and imports outside a trip stay as EA has them. Spa coupons: spacoupontravel (docs/9704).
    public static partial class Fixes
    {
        const int kTcpWould = 121202;  // coupons lost (off) / kept (on) / errors / spare
        const uint kTcpLeft = 122124919u;  // Coupon.kAlarmTime, minutes left
        static readonly FieldInfo sTcpShop = typeof(Coupon).GetField("mLocation", kInstAll);
        static readonly FieldInfo sTcpKind = typeof(Coupon).GetField("mCoupType", kInstAll);
        static readonly FieldInfo sTcpAlarm = typeof(Coupon).GetField("mExpirationAlarmHandle", kInstAll);

        static void ApplyTripCoupon()
        {
            if (sTcpShop == null || sTcpKind == null || sTcpAlarm == null) { AppliedLog().Add("tripcoupon: not found: a field of Coupon"); return; }
            Patch(typeof(Coupon), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) },
                typeof(TcpHook), "InHook", "InOrig");
        }

        // EA said no to this coupon. true: only the shop was missing, on a trip; the coupon stays.
        static bool TcpKeep(Coupon coupon, IPropertyStreamReader reader)
        {
            int[] c = PatchCounters();
            try
            {
                Coupon.CouponType kind = (Coupon.CouponType)sTcpKind.GetValue(coupon);
                if (kind != Coupon.CouponType.BookStore && kind != Coupon.CouponType.GroceryStore) return false;
                if (sTcpShop.GetValue(coupon) != null || GameUtils.IsOnVacation()) return false;  // another reason
                float left;
                reader.ReadFloat(kTcpLeft, out left, 0f);
                if (left <= 0f) return false;
                if (!GameUtils.IsAnyTravelBasedWorld() && (GameStates.ReturningFromWorld == WorldType.Undefined || coupon.Location == null)) return false;
                if (!ShortcutOn("tripcoupon")) { c[kTcpWould]++; return false; }
                coupon.SetNewAlarmTime((AlarmHandle)sTcpAlarm.GetValue(coupon), left, TimeUnit.Minutes);
                c[kTcpWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTcpWould + 2]++; return false; }
        }

        public class TcpHook
        {
            public bool InHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                return InOrig(keys, ids, reader) || TcpKeep((Coupon)(object)this, reader);
            }
            public bool InOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; } // receives Coupon.ImportContent
        }
    }
}
