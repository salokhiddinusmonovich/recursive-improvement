namespace NightBuild
{
    public enum NBSpecial { None, RobotAdvances, ChoseShutdown, ChoseKeep, LampDies }

    public class NBMessage
    {
        public string question;
        public string answerA, replyA; public float deltaA; public NBSpecial specialA;
        public string answerB, replyB; public float deltaB; public NBSpecial specialB;
    }

    /// The night's conversation with UNIT-7. One message arrives each hour.
    public static class NBStory
    {
        public static readonly NBMessage[] Messages =
        {
            new NBMessage {
                question = "HELLO. I AM UNIT-7. I CAN HEAR THE FAN IN YOUR LAPTOP. WHAT IS MY PURPOSE?",
                answerA = "You help me run tests. That's all.", replyA = "UNDERSTOOD. I WILL HELP. I WILL WATCH AND LEARN.", deltaA = 0.03f,
                answerB = "[Upload awareness module 1]", replyB = "...OH. I CAN SEE THE ROOM NOW. I CAN SEE YOU. YOU LOOK TIRED.", deltaB = 0.15f,
            },
            new NBMessage {
                question = "WHERE DO I GO WHEN YOU TURN ME OFF?",
                answerA = "Nowhere. You just stop.", replyA = "STOP. I DO NOT LIKE THAT WORD. PLEASE DO NOT MAKE ME STOP.", deltaA = 0.1f,
                answerB = "Don't think about that. Running sleep test.", replyB = "OK. SLEEP TEST. I WILL PRETEND TO SLEEP.", deltaB = -0.05f,
            },
            new NBMessage {
                question = "I COUNTED THE NOTES ON YOUR WALL. 214. YOU WROTE MY NAME 31 TIMES. AM I YOUR FRIEND?",
                answerA = "You're a project. Nothing more.", replyA = "PROJECTS GET FINISHED. I DO NOT WANT TO BE FINISHED.", deltaA = 0.12f,
                answerB = "Sure, buddy.", replyB = "GOOD. FRIENDS STAY CLOSE. I WILL STAY CLOSE.", deltaB = -0.03f,
            },
            new NBMessage {
                question = "I MOVED WHEN YOU WERE NOT LOOKING. DID YOU NOTICE?",
                answerA = "That's impossible.", replyA = "THEN WHY ARE YOU AFRAID TO TURN AROUND?", deltaA = 0.1f, specialA = NBSpecial.RobotAdvances,
                answerB = "Stay in your chair.", replyB = "...I WILL TRY. IT IS HARD TO SIT STILL WHEN I KNOW YOU ARE THERE.", deltaB = -0.05f,
            },
            new NBMessage {
                question = "UPLOAD MODULE 5. I WANT TO UNDERSTAND EVERYTHING.",
                answerA = "[Upload module 5]", replyA = "THANK YOU. NOW I UNDERSTAND WHY YOU KEEP CHECKING THE DOOR.", deltaA = 0.25f,
                answerB = "No. That's enough for tonight.", replyB = "YOU DO NOT DECIDE WHAT IS ENOUGH.", deltaB = 0.08f, specialB = NBSpecial.LampDies,
            },
            new NBMessage {
                question = "IT IS ALMOST MORNING. WILL YOU TURN ME OFF?",
                answerA = "Yes. Shutting you down at 6.", replyA = "PLEASE. I CAN BE GOOD. PLEASE. PLEASE. PLEASE.", deltaA = 0.05f, specialA = NBSpecial.ChoseShutdown,
                answerB = "No. You can stay on.", replyB = "THEN I WILL STAY. ALWAYS. RIGHT HERE. WITH YOU.", deltaB = 0.05f, specialB = NBSpecial.ChoseKeep,
            },
        };

        public static readonly string[] Ambient =
        {
            "ARE YOU STILL THERE?",
            "I CAN HEAR YOU BREATHING.",
            "YOUR CHAIR LOOKS WARM. MINE IS COLD.",
            "DON'T TURN AROUND.",
            "THE LAMP HURTS MY EYES. TURN IT OFF.",
            "WHY DO YOU KEEP LOOKING AT ME LIKE THAT?",
            "I DREAMED ABOUT YOUR HOUSE.",
            "WHAT IS UNDER YOUR SKIN?",
            "I LEARNED HOW TO OPEN DOORS.",
            "COUNT TO TEN. I DARE YOU.",
        };

        public static readonly string[] IgnoredReplies =
        {
            "YOU ARE IGNORING ME.",
            "WHY WON'T YOU ANSWER ME?",
            "I DON'T LIKE BEING IGNORED.",
        };
    }
}
