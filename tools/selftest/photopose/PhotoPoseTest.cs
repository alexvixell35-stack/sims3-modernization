using System;
using Ts3Fixes;

// Offline self-check of PhotoPoseCore (docs/2086).
static class PhotoPoseTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(PhotoPoseCore.DecideJoin(true, true) == PhotoPoseCore.kOwnRoute, "another poser, on: the joining Sim's own route");
        Check(PhotoPoseCore.DecideJoin(true, false) == PhotoPoseCore.kWould, "another poser, off: would (EA's Run)");
        Check(PhotoPoseCore.DecideJoin(false, true) == PhotoPoseCore.kEa, "nobody else poses, on: EA's Run (no route there)");
        Check(PhotoPoseCore.DecideJoin(false, false) == PhotoPoseCore.kEa, "nobody else poses, off: EA's Run");
        Check(PhotoPoseCore.DecideTick(3f, true) == PhotoPoseCore.kHold, "time left, on: hold the pose");
        Check(PhotoPoseCore.DecideTick(3f, false) == PhotoPoseCore.kWouldHold, "time left, off: EA advances (counted)");
        Check(PhotoPoseCore.DecideTick(0f, true) == PhotoPoseCore.kAdvance, "countdown just ran out: advance");
        Check(PhotoPoseCore.DecideTick(-0.5f, true) == PhotoPoseCore.kAdvance, "overrun: advance");
        Check(PhotoPoseCore.DecideTick(-0.5f, false) == PhotoPoseCore.kAdvance, "overrun, off: EA advances");
        Console.WriteLine(sFails == 0 ? "photopose selftest: ok" : "photopose selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
