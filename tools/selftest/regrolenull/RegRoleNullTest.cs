using System;
using Ts3Fixes;

static class RegRoleNullTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(RegRoleNullCore.Skip(true, false, true), "on, tender without a role: EA's false before the throw");
        Check(RegRoleNullCore.Skip(true, true, false), "on, null tender: EA's false before the throw");
        Check(!RegRoleNullCore.Skip(true, false, false), "on, tender with a role: EA's body runs");
        Check(!RegRoleNullCore.Skip(false, false, true), "off, tender without a role: EA's body runs (and throws)");
        Check(!RegRoleNullCore.Skip(false, true, false), "off, null tender: EA's body runs");
        Check(!RegRoleNullCore.Skip(false, false, false), "off, tender with a role: EA's body runs");
        Console.WriteLine("regrolenull: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
