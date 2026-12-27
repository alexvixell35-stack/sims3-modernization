namespace Ts3Fixes
{
    // Game-independent rules of ImaginaryFriendFix1215.cs (docs/2057). Self-check: tools/selftest/imffix1215.
    public static class ImaginaryFriendFix1215Core
    {
        // cuddledollload: the text for the moodlet's third parameter. EA reads mDoll.GetLocalizedName() and mDoll is null after a
        // load (the buff saves nothing). The doll's own name when one is known, else an empty string (never a throw).
        public static string Name(bool dollKnown, string dollName)
        {
            return dollKnown && dollName != null ? dollName : string.Empty;
        }
    }
}
