using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// v1 ending: the NII gate opens -> fade -> the night street (Street.unity) -> UNIT-7 attacks at the bus stop ->
    /// the kill eats the camera -> "Davomi bor..." -> credits -> menu. Lives across the scene switch.
    public class NBFinale : MonoBehaviour
    {
        public static NBFinale Instance { get; private set; }
        public static bool Done { get; private set; }
        public static string Stage = "";

        float fade; string bigText; float bigA; float creditsY = -1f; Font font;

        public static bool StreetAvailable => Application.CanStreamedLevelBeLoaded(NBStreetFinale.SceneName);

        /// Called by the hunt when the player walks out of the gate.
        public static void Begin()
        {
            if (Instance != null) return;
            var go = new GameObject("NBFinale"); DontDestroyOnLoad(go);
            Instance = go.AddComponent<NBFinale>();
        }

        void Awake() { Done = false; font = Resources.Load<Font>("NBMono"); NBStreetFinale.OnAttack += OnAttack; StartCoroutine(GoStreet()); }
        void OnDestroy() { NBStreetFinale.OnAttack -= OnAttack; NBBlink.OnBlink -= ForwardBlink; if (Instance == this) Instance = null; }
        static void ForwardBlink() { NBStreetGame.NotifyBlink(); }

        IEnumerator GoStreet()
        {
            Stage = "fade_out";
            for (float t = 0; t < 1.6f; t += Time.unscaledDeltaTime) { fade = t / 1.6f; yield return null; }
            fade = 1f;
            Stage = "loading";
            var op = SceneManager.LoadSceneAsync(NBStreetFinale.SceneName);
            while (!op.isDone) yield return null;
            Stage = "street";
            NBStreetGame.RobotsEnabled = false;   // this build: robot-free street (ZARYA-UY dropped)
            Debug.Log("NBFINALE street loaded RobotsEnabled=" + NBStreetGame.RobotsEnabled);
            // the street thread's entry: spawn outside the factory doors (newer street builds); the webcam blink is forwarded too
            NBStreetGame.BeginFromFactoryDoors();   // round 3: static entry, beat 0 = UNIT-7 pounding behind the jammed doors
            NBBlink.OnBlink += ForwardBlink;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) { fade = 1f - t; yield return null; }
            fade = 0f;
        }

        /// UNIT-7 stays locked in the factory: from the doors behind you it keeps hammering for a while, fading as you walk off.
        IEnumerator LockedInside()
        {
            yield return new WaitForSeconds(2.5f);
            var pl = NBStreetFinale.Player != null ? NBStreetFinale.Player : FindFirstObjectByType<NBPlayer>();
            if (pl == null) yield break;
            Vector3 doors = pl.transform.position - pl.transform.forward * 4f + Vector3.up * 2f;
            var clip = NBSoundtrack.Clip("Recorded/nb_rec_impact_scare_01");
            if (clip == null) yield break;
            for (float t = 0; t < 50f && Stage == "street"; )
            {
                int n = Random.Range(2, 5);
                for (int i = 0; i < n; i++) { NBSoundtrack.Play3D(clip, doors, 0.55f, Random.Range(0.45f, 0.6f), 45f, 3f); float w = Random.Range(0.35f, 0.7f); t += w; yield return new WaitForSeconds(w); }
                float gap = Random.Range(3f, 7f); t += gap; yield return new WaitForSeconds(gap);
            }
        }

        void OnAttack(Transform robot) { StartCoroutine(Kill(robot)); }

        IEnumerator Kill(Transform robot)
        {
            Stage = "attack";
            Debug.Log("NBFINALE attack");
            var player = NBStreetFinale.Player;
            if (player == null) player = FindFirstObjectByType<NBPlayer>();
            var cam = player.cam.transform;
            player.InputLocked = true;
            var sr = robot.GetComponent<NBStreetRobot>();
            Transform head = sr != null && sr.head != null ? sr.head : robot;
            var skin = robot.GetComponentInChildren<NBRobotSkin>();
            var audio = NBStreetAudio.Instance;

            // 1) it is right behind you: the camera is yanked round to its face
            player.ForceLook(head, 4f, 26f);
            player.Shake(0.5f);
            if (audio != null) audio.Play2D(audio.servo, 0.9f);
            yield return new WaitForSeconds(0.45f);
            // 2) the jaw opens and the face comes at the lens, centred, at eye height
            bool take = skin != null && skin.HasClip("Attack_JawOpen") && skin.PlayClip("Attack_JawOpen", 0.95f, true);
            if (!take && sr != null) sr.Lunge();
            if (skin != null) { skin.FaceTarget = cam.position; skin.FaceWeight = 0.85f; }
            if (audio != null) { NBScreamer.MarkSting(); audio.Sting(0.7f * NBScreamer.StingVolume); audio.Play2D(audio.attack, 0.75f * NBScreamer.StingVolume); }
            player.Punch(1f); player.Shake(1.2f);
            for (float t = 0; t < 0.75f; t += Time.deltaTime)
            {
                float l = Mathf.SmoothStep(0f, 1f, t / 0.75f);
                Vector3 f = cam.forward; f.y = 0; f.Normalize();
                Vector3 want = cam.position + f * Mathf.Lerp(0.9f, 0.22f, l) - Vector3.up * 0.04f;
                robot.position += (want - head.position) * 0.5f;
                if (skin != null) skin.FaceTarget = cam.position;
                yield return null;
            }
            // 3) hard cut
            fade = 1f;
            if (audio != null) audio.StopAll();
            Stage = "black";
            yield return new WaitForSeconds(2.0f);
            bigText = "Davomi bor...";
            Stage = "tbc";
            for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime) { bigA = t / 1.5f; yield return null; }
            yield return new WaitForSeconds(3f);
            for (float t = 0; t < 1.2f; t += Time.unscaledDeltaTime) { bigA = 1f - t / 1.2f; yield return null; }
            // the stats card
            bigText = NBEndStats.Card(); Stage = "stats"; Debug.Log("NBFINALE stats " + bigText.Replace("\n", " | "));
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) { bigA = t; yield return null; }
            for (float t = 0; t < (NBHunt.Auto ? 2f : 6f) && !(Input.anyKeyDown && t > 1f && !NBHunt.Auto); t += Time.unscaledDeltaTime) yield return null;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) { bigA = 1f - t; yield return null; }
            bigText = null;
            // 4) credits
            Stage = "credits";
            Debug.Log("NBFINALE credits");
            creditsY = Screen.height;
            while (creditsY > -CreditsHeight()) { creditsY -= Time.unscaledDeltaTime * Screen.height * 0.07f; if (Input.anyKeyDown && !NBHunt.Auto) break; yield return null; }
            // post-credits: 10 s for chapter 2
            bigText = NBEndStats.PostCredits; Stage = "postcredits";
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) { bigA = t; yield return null; }
            yield return new WaitForSeconds(NBHunt.Auto ? 2f : 9f);
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) { bigA = 1f - t; yield return null; }
            bigText = null;
            Done = true; Stage = "done";
            Debug.Log("NBFINALE done");
            if (!NBHunt.Auto) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; NBStreetFinale.ReturnToMenu(); Destroy(gameObject); }
        }

        static string Credits =>
            NBCredits.GameTitle + "\n\n" +
            "Chapter 1 — NII\n\n" +
            NBCredits.Developer + "\n" + NBCredits.Contact + "\n\n\n" +
            NBCredits.ThirdParty + "\n\n" +
            "Street: Poly Haven, ambientCG (CC0)\n" +
            "\"German 70s hatchback lowpoly\" by artie31, OpenGameArt (CC BY 4.0)\n\n\n" +
            "Davomi bor...";
        float CreditsHeight() => Screen.height * 1.4f;

        void OnGUI()
        {
            GUI.depth = -100;
            float w = Screen.width, h = Screen.height;
            if (fade > 0.001f) { GUI.color = new Color(0, 0, 0, fade); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); GUI.color = Color.white; }
            var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, font = font, wordWrap = true };
            if (!string.IsNullOrEmpty(bigText) && bigA > 0f)
            {
                st.fontSize = Mathf.RoundToInt(h * 0.05f); GUI.color = new Color(0.85f, 0.85f, 0.82f, bigA);
                GUI.Label(new Rect(0, 0, w, h), bigText, st); GUI.color = Color.white;
            }
            if (Stage == "credits")
            {
                st.alignment = TextAnchor.UpperCenter; st.fontSize = Mathf.RoundToInt(h * 0.026f); GUI.color = new Color(0.8f, 0.8f, 0.78f);
                GUI.Label(new Rect(w * 0.1f, creditsY, w * 0.8f, h * 1.4f), Credits, st); GUI.color = Color.white;
            }
        }
    }
}
