using UnityEngine;

namespace NightBuild
{
    /// End-of-chapter stats card (review item 30) and the post-credits lines (item 31). Shared with the street thread:
    /// show NBEndStats.Card() before the credits and NBEndStats.PostCredits after them.
    public static class NBEndStats
    {
        public static string Card()
        {
            var d = NBSave.Load();
            float secs = (d != null ? d.playSeconds : 0f) + (NBSave.SessionStart >= 0f ? Time.unscaledTime - NBSave.SessionStart : Time.timeSinceLevelLoad);
            int m = Mathf.FloorToInt(secs / 60f), s = Mathf.FloorToInt(secs % 60f);
            string blinks = NBHunt.BlinkMode || NBBlink.TotalBlinks > 0 ? "\nMiltillashlar (kamera):  " + NBBlink.TotalBlinks : "";
            return "1-BOB TUGADI\n\n" +
                   "Vaqt:  " + m + " daq " + s.ToString("00") + " s\n" +
                   "O'limlar:  " + NBBrain.Deaths + "\n" +
                   "Shkaf tekshiruvlari:  " + NBBrain.LockerChecks + "   ·   topildingiz:  " + NBBrain.LockerFinds +
                   blinks;
        }

        public const string PostCredits = "2-BOB\n\nZARYA-UY uyg'ondi.\n\nO'ynaganingiz uchun rahmat!\n\n[ QR / havola — tez kunda ]";
    }
}
