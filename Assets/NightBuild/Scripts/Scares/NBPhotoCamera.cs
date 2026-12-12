using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// [Right mouse] old instant camera. The flash freezes UNIT-7 for a while if it's in the shot,
    /// lights the whole room for a split second, and the photo slides into the corner of the screen.
    /// Sometimes the photo shows something that isn't there.
    public class NBPhotoCamera : MonoBehaviour
    {
        public static NBPhotoCamera Instance { get; private set; }
        public int film = 4;
        public float freezeSeconds = 9f;
        public float chaseFreezeSeconds = 4.5f;
        public float cooldown = 2.5f;
        public float freezeRange = 7.5f;

        public RenderTexture Photo { get; private set; }
        public float PhotoAge { get; private set; } = 99f;
        public float FlashWhite { get; private set; }
        public bool LastPhotoHaunted { get; private set; }
        /// The director turns this on from 2 AM: the next empty photo may show it right in front of you.
        public bool GhostArmed { get; set; }

        NBNightManager night;
        Camera shotCam;
        Light flashLight;
        float cool;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        public void AddFilm(int n) { film += n; }

        void Update()
        {
            if (night == null) return;
            cool -= Time.deltaTime;
            PhotoAge += Time.deltaTime;
            FlashWhite = Mathf.MoveTowards(FlashWhite, 0f, Time.deltaTime * 4f);
            if (!night.Running || night.TerminalOpen || NBNotes.Reading) return;
            if (NBInputX.Pressed(NBAct.Photo))
            {
                if (film <= 0 || cool > 0f)
                {
                    NBStingers.Instance.Ui(NBStingers.Instance.lockClick, 0.4f);
                    if (film <= 0 && NBDirector.Instance != null) NBDirector.Instance.Note("no-film");
                    return;
                }
                StartCoroutine(TakePhoto());
            }
        }

        void EnsureRig()
        {
            if (shotCam != null) return;
            var cam = night.player.cam;
            Photo = new RenderTexture(384, 288, 16);
            shotCam = new GameObject("PhotoCam").AddComponent<Camera>();
            shotCam.CopyFrom(cam);
            shotCam.targetTexture = Photo;
            shotCam.enabled = false;
            flashLight = new GameObject("CameraFlash").AddComponent<Light>();
            flashLight.transform.SetParent(cam.transform, false);
            flashLight.type = LightType.Point;
            flashLight.range = 10f;
            flashLight.intensity = 0f;
            flashLight.color = new Color(0.9f, 0.95f, 1f);
            flashLight.shadows = LightShadows.None;
            flashLight.enabled = false;
        }

        IEnumerator TakePhoto()
        {
            EnsureRig();
            film--;
            cool = cooldown;
            var st = NBStingers.Instance;
            st.Ui(st.flashPop, 0.7f);
            yield return new WaitForSeconds(0.45f); // capacitor charge whine
            if (!night.Running) yield break;

            var robot = night.robot;
            var cam = night.player.cam;
            bool inShot = robot != null && InShot(robot, cam);

            flashLight.enabled = true;
            flashLight.intensity = 9f;
            FlashWhite = 1f;
            st.Ui(st.shutter, 0.9f);

            // the photo
            shotCam.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            shotCam.fieldOfView = cam.fieldOfView;
            LastPhotoHaunted = false;
            bool ghost = !inShot && GhostArmed && robot != null && !robot.Attacking && !robot.Scripted && !robot.Peeking && Random.value < 0.45f;
            if (ghost)
            {
                Vector3 fwd = cam.transform.forward; fwd.y = 0; fwd.Normalize();
                Vector3 feet = cam.transform.position + fwd * 1.1f; feet.y = 0f;
                robot.BeginPeek(feet, Quaternion.LookRotation(-fwd, Vector3.up), NBPose.Reach);
                shotCam.Render();
                robot.EndPeek();
                LastPhotoHaunted = true;
                GhostArmed = Random.value < 0.5f;
            }
            else shotCam.Render();
            PhotoAge = 0f;

            yield return new WaitForSeconds(0.08f);
            flashLight.intensity = 0f;
            flashLight.enabled = false;

            if (inShot)
            {
                bool chase = NBChase.Instance != null && NBChase.Instance.Active;
                robot.FreezeTime = chase ? chaseFreezeSeconds : freezeSeconds;
                if (chase) NBChase.Instance.Stun(chaseFreezeSeconds);
                robot.PlayGlitch(0.8f);
                night.Spike(0.3f);
                if (NBDirector.Instance != null) NBDirector.Instance.Note("photo-freeze");
            }
            if (LastPhotoHaunted)
            {
                if (NBDirector.Instance != null) NBDirector.Instance.Note("photo-ghost");
                yield return new WaitForSeconds(1.1f); // the photo "develops"
                st.Play(NBSting.Hit, 0.9f);
                night.Spike(0.7f);
                night.player.Shake(0.5f);
            }
        }

        bool InShot(NBRobot robot, Camera cam)
        {
            if (robot.Body == null || robot.Body.head == null) return false;
            Vector3[] probes = { robot.Body.head.position, robot.Body.torso.position + robot.Body.torso.up * 0.3f };
            foreach (var p in probes)
            {
                Vector3 v = cam.WorldToViewportPoint(p);
                if (v.z <= 0.05f || v.z > freezeRange || v.x < 0.05f || v.x > 0.95f || v.y < 0.05f || v.y > 0.95f) continue;
                if (Physics.Linecast(cam.transform.position, p, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            return false;
        }

        void OnDestroy() { if (Photo != null) Photo.Release(); }
    }
}
