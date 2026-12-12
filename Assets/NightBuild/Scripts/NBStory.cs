namespace NightBuild
{
    public enum NBSpecial { None, RobotAdvances, ChoseShutdown, ChoseKeep, LampDies }

    /// One conversation step. Text comes from NBLoc using the id (m0, m1...).
    public class NBMessage
    {
        public string id;
        public float deltaA, deltaB;
        public NBSpecial specialA, specialB;
        public string question => NBLoc.T(id + "_q");
        public string answerA => NBLoc.T(id + "_a");
        public string answerB => NBLoc.T(id + "_b");
        public string replyAKey => id + "_ra";
        public string replyBKey => id + "_rb";
    }

    /// The night's conversation with UNIT-7. One message arrives each hour.
    public static class NBStory
    {
        public static readonly NBMessage[] Messages =
        {
            new NBMessage { id = "m0", deltaA = 0.03f, deltaB = 0.15f },
            new NBMessage { id = "m1", deltaA = 0.1f, deltaB = -0.05f },
            new NBMessage { id = "m2", deltaA = 0.12f, deltaB = -0.03f },
            new NBMessage { id = "m3", deltaA = 0.1f, specialA = NBSpecial.RobotAdvances, deltaB = -0.05f },
            new NBMessage { id = "m4", deltaA = 0.25f, deltaB = 0.08f, specialB = NBSpecial.LampDies },
            new NBMessage { id = "m5", deltaA = 0.05f, specialA = NBSpecial.ChoseShutdown, deltaB = 0.05f, specialB = NBSpecial.ChoseKeep },
        };

        public const int AmbientCount = 10;
        public const int IgnoredCount = 3;
    }
}
