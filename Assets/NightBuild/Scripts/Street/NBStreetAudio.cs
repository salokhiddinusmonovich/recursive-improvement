using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Street sound: wind and a low drone bed, far-off dogs and trains now and then, buzz on every lamp.
    /// Every clip is a serialized slot: drop the sound pack's clips in and they replace the placeholders.
    public class NBStreetAudio : MonoBehaviour
    {
        [Header("Beds (2D loops)")]
        public AudioClip wind;
        public AudioClip drone;           // Soviet-mood drone / music
        public AudioClip cityBed;         // far traffic hum, optional
        public AudioClip windStrong;      // crossfaded in near the end of the street
        public AudioClip[] gusts;
        [Header("One-shots far away (3D)")]
        public AudioClip[] dogs;
        public AudioClip[] trains;
        [Header("Lamps")]
        public AudioClip lampBuzz;
        public AudioClip lampPop;         // the crack when a lamp dies
        public AudioClip[] lampFlickers;  // short crackles while a lamp fails
        [Header("Robot / finale")]
        public AudioClip[] robotSteps;
        public AudioClip servo;
        public AudioClip sting;
        public AudioClip attack;
        public AudioClip geiger;          // 3D crackle loop near the radiation sign and the burned car
        public Transform[] geigerSpots;
        [Header("Mix")]
        [Range(0, 1)] public float windVolume = 0.45f;
        [Range(0, 1)] public float droneVolume = 0.22f;
        [Range(0, 1)] public float cityVolume = 0.18f;
        [Range(0, 1)] public float lampVolume = 0.35f;
        public Vector2 dogEvery = new Vector2(30f, 90f);
        public Vector2 trainEvery = new Vector2(50f, 80f);
        public int maxTrains = 2;
        public Vector2 gustEvery = new Vector2(14f, 30f);
        [Tooltip("The music starts silent and fades in when StartMusic() is called (after the gate).")]
        public float musicFade = 6f;

        AudioSource windSrc, droneSrc, citySrc, farSrc, oneShot, strongSrc;
        float duckK = 1f, musicK, strongK;
        public static NBStreetAudio Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            if (wind == null) wind = MakeWind();
            if (lampBuzz == null) lampBuzz = NBAudio.Hum();
            if (sting == null) sting = NBAudio.Sting();
            if (servo == null) servo = NBAudio.Servo();
            if (lampPop == null) lampPop = NBAudio.Glitch();
            windSrc = Loop(wind, windVolume);
            droneSrc = Loop(drone, 0f);
            strongSrc = Loop(windStrong, 0f);
            citySrc = Loop(cityBed, cityVolume);
            var far = new GameObject("FarSounds"); far.transform.SetParent(transform, false);
            farSrc = far.AddComponent<AudioSource>();
            farSrc.spatialBlend = 0.85f; farSrc.rolloffMode = AudioRolloffMode.Linear; farSrc.minDistance = 5f; farSrc.maxDistance = 400f;
            farSrc.dopplerLevel = 0f;
            oneShot = gameObject.AddComponent<AudioSource>(); oneShot.spatialBlend = 0f;
        }

        void Start()
        {
            foreach (var l in FindObjectsByType<NBStreetLamp>(FindObjectsSortMode.None)) SetupLampBuzz(l);
            StartCoroutine(Far(dogs, dogEvery, 0.55f));
            StartCoroutine(Far(trains, trainEvery, 0.5f, maxTrains));
            StartCoroutine(Far(gusts, gustEvery, 0.6f, -1, 30f, 60f));
            if (geiger != null && geigerSpots != null)
                foreach (var gs in geigerSpots)
                {
                    if (gs == null) continue;
                    var s = gs.gameObject.AddComponent<AudioSource>();
                    s.clip = geiger; s.loop = true; s.volume = 0.6f; s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Linear;
                    s.minDistance = 0.5f; s.maxDistance = 6f; s.dopplerLevel = 0f; s.time = Random.Range(0f, geiger.length * 0.9f); s.Play();
                }
        }

        public void StartMusic() { musicK = Mathf.Max(musicK, 0.0001f); musicTarget = 1f; }
        float musicTarget;
        /// 0..1: how much of the strong wind replaces the normal bed.
        public void SetStrongWind(float k) { strongTarget = Mathf.Clamp01(k); }
        float strongTarget;

        void Update()
        {
            float dt = Time.deltaTime;
            musicK = Mathf.MoveTowards(musicK, musicTarget, dt / Mathf.Max(0.1f, musicFade));
            strongK = Mathf.MoveTowards(strongK, strongTarget, dt / 5f);
            if (droneSrc) droneSrc.volume = droneVolume * musicK * duckK;
            if (windSrc) windSrc.volume = windVolume * (1f - strongK * 0.7f) * duckK;
            if (strongSrc) strongSrc.volume = windVolume * strongK * duckK;
            if (citySrc) citySrc.volume = cityVolume * duckK;
        }

        public AudioClip RandomFlicker() => lampFlickers != null && lampFlickers.Length > 0 ? lampFlickers[Random.Range(0, lampFlickers.Length)] : null;

        public void SetupLampBuzz(NBStreetLamp l)
        {
            if (l.buzz == null)
            {
                l.buzz = l.gameObject.AddComponent<AudioSource>();
            }
            var s = l.buzz;
            s.clip = lampBuzz; s.loop = true; s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 1f; s.maxDistance = 14f; s.volume = lampVolume * (l.mode == NBStreetLamp.Mode.Flicker ? 1.4f : 1f);
            s.dopplerLevel = 0f; s.pitch = Random.Range(0.94f, 1.06f);
            if (l.mode != NBStreetLamp.Mode.Dead && s.clip != null) { s.time = Random.Range(0f, s.clip.length * 0.9f); s.Play(); }
        }

        AudioSource Loop(AudioClip c, float v)
        {
            if (c == null) return null;
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = c; s.loop = true; s.volume = v; s.spatialBlend = 0f; s.Play();
            return s;
        }

        IEnumerator Far(AudioClip[] set, Vector2 every, float vol, int maxPlays = -1, float minR = 120f, float maxR = 260f)
        {
            if (set == null || set.Length == 0) yield break;
            yield return new WaitForSeconds(Random.Range(every.x * 0.4f, every.x));
            int plays = 0;
            while (maxPlays < 0 || plays++ < maxPlays)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector2 r = Random.insideUnitCircle.normalized * Random.Range(minR, maxR);
                    farSrc.transform.position = cam.transform.position + new Vector3(r.x, 10f, r.y);
                    var c = set[Random.Range(0, set.Length)];
                    if (c != null) farSrc.PlayOneShot(c, vol);
                }
                yield return new WaitForSeconds(Random.Range(every.x, every.y));
            }
        }

        /// A one-shot far away in a random direction (siren, loudspeaker echo).
        public void PlayFar(AudioClip c, float vol)
        {
            var cam = Camera.main; if (c == null || cam == null) return;
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(150f, 250f);
            farSrc.transform.position = cam.transform.position + new Vector3(r.x, 15f, r.y);
            farSrc.PlayOneShot(c, vol);
        }

        public void Sting(float v = 1f) { if (sting != null) oneShot.PlayOneShot(sting, v); }
        public void Play2D(AudioClip c, float v = 1f) { if (c != null) oneShot.PlayOneShot(c, v); }

        /// Duck the beds (near-silence before a scare) toward k (1 = normal) over 'seconds'.
        public void Duck(float k, float seconds) { StopCoroutine(nameof(DuckRoutine)); StartCoroutine(DuckRoutine(k, seconds)); }
        IEnumerator DuckRoutine(float k, float seconds)
        {
            float d0 = duckK;
            for (float t = 0; t < seconds; t += Time.deltaTime) { duckK = Mathf.Lerp(d0, k, t / seconds); yield return null; }
            duckK = k;
        }

        public void StopAll()
        {
            StopAllCoroutines();
            foreach (var s in GetComponentsInChildren<AudioSource>()) if (s != oneShot) s.Stop();
            foreach (var l in FindObjectsByType<NBStreetLamp>(FindObjectsSortMode.None)) if (l.buzz) l.buzz.Stop();
        }

        /// Placeholder wind: brown noise with slow gusts, 20 s, seamless (crossfaded ends).
        static AudioClip MakeWind()
        {
            const int rate = 22050; float secs = 20f; int n = (int)(rate * secs);
            var d = new float[n]; var rng = new System.Random(11);
            float b = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rng.NextDouble() * 2 - 1);
                b = (b + 0.02f * w) / 1.02f;
                float t = i / (float)rate;
                float gust = 0.55f + 0.45f * Mathf.PerlinNoise(t * 0.18f, 3.3f);
                float k = 0.02f + 0.06f * gust;
                lp += (w - lp) * k;
                d[i] = (b * 3.5f + lp * 0.9f) * gust;
            }
            int fade = rate * 2;
            for (int i = 0; i < fade; i++) { float a = i / (float)fade; d[i] = d[i] * a + d[n - fade + i] * (1 - a); }
            System.Array.Resize(ref d, n - fade);
            float peak = 0.001f; foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < d.Length; i++) d[i] = d[i] / peak * 0.8f;
            var c = AudioClip.Create("nb_wind", d.Length, 1, rate, false); c.SetData(d, 0);
            return c;
        }
    }
}
