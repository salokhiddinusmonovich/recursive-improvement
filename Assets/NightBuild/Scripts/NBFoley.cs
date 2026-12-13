// NBFoley: the player's own close foley (footsteps per surface, cloth, jump/land, scuffs, breathing).
// Audio v2. Clips live in Assets/NightBuild/Audio/Player/ (real recordings, see MANIFEST_player.md).
//
// ---------------------------------------------------------------------------------------------
// SETUP
//   1. Put NBFoley on the player object (the one with NBPlayer + CharacterController).
//   2. Menu "NightBuild/Audio/Assign Player Foley" fills every clip array from the folder
//      (or call NightBuild.NBFoleySetup.Assign(foley) / EnsureOnPlayer(go) from a scene builder).
//      The folder is NOT under Resources, so clips are assigned in the editor and serialized.
//
// INTEGRATION WITH NBPlayer (NBPlayer itself was not changed by the audio pass):
//   Awake():   foley = GetComponent<NBFoley>() ?? gameObject.AddComponent<NBFoley>();
//              and stop creating the old `feet` source / NBAudio.Footstep() clip.
//   Update(), after cc.Move(...):
//              foley.Tick(cc.velocity, grounded, Sprinting, Crouching, Stamina);
//              -> REMOVE the old step block (`stepT += dt * moving; if (stepT > ...) { ... feet.PlayOneShot(stepClip ...) }`).
//                 Keep stepT/bobT for the head bob if you like; NBFoley counts its own stride distance.
//   Jump:      where verticalVel = 4.2f is set:            foley.OnJump();
//   Landing:   replace `feet.pitch = 0.7f; feet.PlayOneShot(stepClip, 1f);` with
//              foley.OnLand(Mathf.Abs(verticalVelBeforeLanding));  (or wasAirTime * 9.81f)
//              NBFoley also detects landings inside Tick (autoDetectLanding); a second call within
//              0.2 s is ignored, so calling both is safe.
//   ScriptStep(): replace the body with foley.StepNow();
//   UpdateBreath(): DELETE the NBAudio.Breathing() loop (looped source + pitch-with-stamina).
//              Breathing is now event driven from Tick (stamina + sprinting). Outside ActionControls,
//              Tick still works (pass Stamina = 1, running = shift-walk).
//   Scares:    foley.Scared(4f) (shaky breaths for 4 s), hiding: foley.HoldBreath(true/false).
//   Noise:     subscribe foley.OnStep (surface, loudness 0..1) if the robot should hear steps.
// ---------------------------------------------------------------------------------------------

using UnityEngine;
using UnityEngine.Audio;

namespace NightBuild
{
    public enum NBSurface { Concrete = 0, Tile = 1, Metal = 2, Wood = 3, Asphalt = 4, Gravel = 5, Wet = 6 }

    [DisallowMultipleComponent]
    public class NBFoley : MonoBehaviour
    {
        public const int SurfaceCount = 7;

        [System.Serializable]
        public class SurfaceClips
        {
            public string name;
            public AudioClip[] walk = new AudioClip[0];
            public AudioClip[] run = new AudioClip[0];
            public AudioClip[] crouch = new AudioClip[0];
        }

        [Header("Clips (filled by NightBuild/Audio/Assign Player Foley)")]
        public SurfaceClips[] surfaces = NewSurfaceArray();
        public AudioClip[] jump = new AudioClip[0];
        public AudioClip[] landConcrete = new AudioClip[0];
        public AudioClip[] landMetal = new AudioClip[0];
        public AudioClip[] landWood = new AudioClip[0];
        public AudioClip[] scuff = new AudioClip[0];
        public AudioClip[] clothWalk = new AudioClip[0];
        public AudioClip[] clothRun = new AudioClip[0];
        public AudioClip[] clothTurn = new AudioClip[0];
        public AudioClip[] breathRunIn = new AudioClip[0];
        public AudioClip[] breathRunOut = new AudioClip[0];
        public AudioClip[] breathExhausted = new AudioClip[0];
        public AudioClip[] breathScared = new AudioClip[0];
        public AudioClip[] breathCalm = new AudioClip[0];
        public AudioClip breathHoldRelease;

        [Header("Mix")]
        public AudioMixerGroup mixerGroup;
        [Range(0f, 1f)] public float feetVolume = 1f;
        [Range(0f, 1f)] public float breathVolume = 0.9f;
        [Tooltip("Relative gait levels (files are already levelled: walk -26, run -25, crouch -31 LUFS momentary).")]
        [Range(0f, 1f)] public float walkGain = 0.8f, runGain = 1f, crouchGain = 0.9f;
        [Tooltip("Cloth layer under each running step, dB (spec: -10).")]
        public float clothRunDb = -10f;
        public float clothWalkDb = -16f, clothCrouchDb = -14f;

        [Header("Stride (m of horizontal travel per step)")]
        public float strideWalk = 0.75f, strideRun = 1.1f, strideCrouch = 0.55f;
        public float minMoveSpeed = 0.2f;

        [Header("Surface detection")]
        public LayerMask groundMask = ~0;
        public float rayStartHeight = 0.3f, rayLength = 1.4f;
        [Tooltip("Inspector override; scripts can use the SurfaceOverride property instead.")]
        public bool overrideSurface;
        public NBSurface overrideSurfaceValue = NBSurface.Concrete;

        [Header("Behaviour")]
        public bool autoDetectLanding = true;
        [Tooltip("Body turn rustle when the player spins fast (deg/s).")]
        public float turnRustleSpeed = 260f;
        [Tooltip("Tick yourself from the CharacterController (only if NBPlayer does not call Tick).")]
        public bool selfDrive = false;
        public float selfDriveRunSpeed = 3.2f;

        /// Force a surface (null = detect from the ground under the player).
        public NBSurface? SurfaceOverride
        {
            get { return overrideSurface ? overrideSurfaceValue : (NBSurface?)null; }
            set { overrideSurface = value.HasValue; if (value.HasValue) overrideSurfaceValue = value.Value; }
        }
        /// The surface under the player at the last step.
        public NBSurface CurrentSurface { get; private set; }
        /// 0..1 how out of breath the player is (drives breathing).
        public float Exertion { get; private set; }
        public bool HoldingBreath { get; private set; }
        /// Called on every step / landing: surface and loudness 0..1 (e.g. for the robot's hearing).
        public event System.Action<NBSurface, float> OnStep;

        AudioSource feet, breath;
        float distAcc, stillTime, lastLandTime = -10f, airTime, minAirVy, lastYaw, lastTurnRustle = -10f;
        bool wasGrounded = true, wasMovingFast, externallyTicked;
        // breathing state
        float nextBreathTime, scaredUntil, holdStart;
        int breathPhase; // 0 = next is inhale, 1 = next is exhale
        int cycleCount;
        bool wasExerted;
        float selfStamina = 1f;
        readonly System.Collections.Generic.Dictionary<AudioClip[], int> lastIndex = new System.Collections.Generic.Dictionary<AudioClip[], int>();
        readonly System.Collections.Generic.Dictionary<int, NBSurface> surfaceCache = new System.Collections.Generic.Dictionary<int, NBSurface>();
        CharacterController cc;

        static SurfaceClips[] NewSurfaceArray()
        {
            var a = new SurfaceClips[SurfaceCount];
            for (int i = 0; i < SurfaceCount; i++) a[i] = new SurfaceClips { name = ((NBSurface)i).ToString() };
            return a;
        }

        void Reset() { surfaces = NewSurfaceArray(); }

        void OnValidate()
        {
            if (surfaces == null || surfaces.Length != SurfaceCount)
            {
                var old = surfaces; surfaces = NewSurfaceArray();
                if (old != null) for (int i = 0; i < Mathf.Min(old.Length, SurfaceCount); i++) if (old[i] != null) surfaces[i] = old[i];
            }
            for (int i = 0; i < SurfaceCount; i++) if (surfaces[i] != null) surfaces[i].name = ((NBSurface)i).ToString();
        }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            feet = MakeSource("NBFoley_Feet");
            breath = MakeSource("NBFoley_Breath");
            lastYaw = transform.eulerAngles.y;
            CurrentSurface = NBSurface.Concrete;
        }

        AudioSource MakeSource(string label)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = false; s.spatialBlend = 0f; s.dopplerLevel = 0f;
            s.priority = 40; s.volume = 1f;
            if (mixerGroup != null) s.outputAudioMixerGroup = mixerGroup;
            return s;
        }

        void Update()
        {
            if (!selfDrive || externallyTicked || cc == null || !cc.enabled) return;
            Vector3 v = cc.velocity;
            float sp = new Vector2(v.x, v.z).magnitude;
            bool running = sp > selfDriveRunSpeed;
            bool crouching = cc.height < 1.3f;
            selfStamina = Mathf.Clamp01(selfStamina + (running ? -Time.deltaTime / 6.5f : Time.deltaTime / 6f));
            TickInternal(v, cc.isGrounded, running, crouching, selfStamina, Time.deltaTime);
        }

        // ================================================================= public API

        /// Call once per frame from the player controller.
        public void Tick(Vector3 velocity, bool grounded, bool running, bool crouching, float stamina01)
        {
            externallyTicked = true;
            TickInternal(velocity, grounded, running, crouching, stamina01, Time.deltaTime);
        }

        /// A single walking step now (scripted walks, cutscenes, teleport moves).
        public void StepNow() { StepNow(false, false); }
        public void StepNow(bool running, bool crouching)
        {
            CurrentSurface = DetectSurface();
            PlayStep(CurrentSurface, running ? 1 : crouching ? 2 : 0, 1f);
        }

        public void OnJump()
        {
            PlayFeet(jump, feetVolume * 0.9f);
            PlayFeet(clothRun, feetVolume * Db(-8f));
            airTime = 0f; minAirVy = 0f; wasGrounded = false;
        }

        /// fallSpeed in m/s (positive). ~3 = small hop, 6+ = hard fall.
        public void OnLand(float fallSpeed)
        {
            if (Time.time - lastLandTime < 0.2f) return;
            lastLandTime = Time.time;
            fallSpeed = Mathf.Abs(fallSpeed);
            float k = Mathf.Clamp01((fallSpeed - 2f) / 6f);
            float vol = feetVolume * Mathf.Lerp(0.65f, 1f, k);
            var s = DetectSurface(); CurrentSurface = s;
            AudioClip[] land = s == NBSurface.Metal ? landMetal : s == NBSurface.Wood ? landWood : landConcrete;
            if (land == null || land.Length == 0) land = landConcrete;
            PlayFeet(land, vol);
            // surfaces without their own landing get their own texture on top (crunch, splash, grit)
            if (s == NBSurface.Gravel || s == NBSurface.Wet || s == NBSurface.Asphalt || s == NBSurface.Tile)
                PlayFeet(Clips(s, 1), vol * 0.75f);
            PlayFeet(clothRun, vol * Db(-9f));
            if (k > 0.6f && scuff != null && scuff.Length > 0) PlayFeet(scuff, vol * 0.6f);
            if (k > 0.5f && !HoldingBreath && breathRunOut != null && breathRunOut.Length > 0)
            {
                PlayBreath(breathRunOut, breathVolume * 0.6f);
                nextBreathTime = Mathf.Max(nextBreathTime, Time.time + 0.9f);
                breathPhase = 0;
            }
            if (OnStep != null) OnStep(s, Mathf.Lerp(0.6f, 1f, k));
        }

        /// Shaky, scared breathing for the next `seconds` (stacks by taking the later end time).
        public void Scared(float seconds)
        {
            scaredUntil = Mathf.Max(scaredUntil, Time.time + seconds);
            if (!HoldingBreath && Time.time + 0.15f < nextBreathTime && Exertion < 0.5f) nextBreathTime = Time.time + 0.15f;
        }

        /// true: stop breathing (hiding). false: release with a gasp.
        public void HoldBreath(bool hold)
        {
            if (hold == HoldingBreath) return;
            HoldingBreath = hold;
            if (hold)
            {
                holdStart = Time.time;
                if (breath != null) breath.Stop();
            }
            else
            {
                float held = Time.time - holdStart;
                if (breathHoldRelease != null && breath != null)
                {
                    breath.pitch = Random.Range(0.97f, 1.03f);
                    breath.PlayOneShot(breathHoldRelease, breathVolume * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(held / 6f)));
                    nextBreathTime = Time.time + breathHoldRelease.length + 0.5f;
                }
                // holding your breath costs air: breathe harder for a while
                Exertion = Mathf.Max(Exertion, Mathf.Clamp01(held / 10f) * 0.6f);
                breathPhase = 0;
            }
        }

        // ================================================================= movement

        void TickInternal(Vector3 velocity, bool grounded, bool running, bool crouching, float stamina01, float dt)
        {
            if (dt <= 0f) return;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;

            // landing detection
            if (!grounded)
            {
                airTime += dt;
                minAirVy = Mathf.Min(minAirVy, velocity.y);
            }
            else if (!wasGrounded)
            {
                if (autoDetectLanding && airTime > 0.18f) OnLand(Mathf.Max(-minAirVy, airTime * 9.81f * 0.5f));
                airTime = 0f; minAirVy = 0f;
            }
            wasGrounded = grounded;

            // steps by distance travelled
            int gait = crouching ? 2 : running ? 1 : 0;
            float stride = gait == 2 ? strideCrouch : gait == 1 ? strideRun : strideWalk;
            if (grounded && speed > minMoveSpeed)
            {
                if (stillTime > 0.25f) distAcc = stride * 0.55f;   // first step comes quickly after starting
                stillTime = 0f;
                distAcc += speed * dt;
                if (distAcc >= stride)
                {
                    distAcc -= stride;
                    if (distAcc > stride) distAcc = 0f;
                    CurrentSurface = DetectSurface();
                    float speedK = gait == 1 ? Mathf.Clamp01(speed / 4.4f) : 1f;
                    PlayStep(CurrentSurface, gait, Mathf.Lerp(0.85f, 1f, speedK));
                }
            }
            else stillTime += dt;
            // a hard stop out of a sprint: the shoe catches the floor
            if (grounded && wasMovingFast && speed < 0.6f)
            {
                PlayFeet(scuff, feetVolume * 0.55f);
                wasMovingFast = false;
            }
            else wasMovingFast = grounded && (speed > 3f || (wasMovingFast && speed >= 0.6f));

            // body turn rustle
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) / dt;
            lastYaw = yaw;
            if (yawRate > turnRustleSpeed && Time.time - lastTurnRustle > 0.9f)
            {
                lastTurnRustle = Time.time;
                PlayFeet(clothTurn, feetVolume * Db(-12f));
            }

            UpdateBreathing(running && speed > 1f, crouching, stamina01, dt);
        }

        void PlayStep(NBSurface s, int gait, float k)
        {
            var clips = Clips(s, gait);
            if ((clips == null || clips.Length == 0) && s != NBSurface.Concrete) clips = Clips(NBSurface.Concrete, gait);
            float g = gait == 1 ? runGain : gait == 2 ? crouchGain : walkGain;
            float vol = feetVolume * g * k;
            PlayFeet(clips, vol);
            if (gait == 1) PlayFeet(clothRun, vol * Db(clothRunDb));
            else if (gait == 2) { if (Random.value < 0.6f) PlayFeet(clothWalk, vol * Db(clothCrouchDb)); }
            else if (Random.value < 0.5f) PlayFeet(clothWalk, vol * Db(clothWalkDb));
            if (OnStep != null) OnStep(s, gait == 1 ? 1f : gait == 2 ? 0.25f : 0.6f);
        }

        AudioClip[] Clips(NBSurface s, int gait)
        {
            int i = (int)s;
            if (surfaces == null || i >= surfaces.Length || surfaces[i] == null) return null;
            return gait == 1 ? surfaces[i].run : gait == 2 ? surfaces[i].crouch : surfaces[i].walk;
        }

        void PlayFeet(AudioClip[] set, float vol)
        {
            var c = Pick(set);
            if (c == null || feet == null) return;
            feet.pitch = Random.Range(0.95f, 1.05f);
            feet.PlayOneShot(c, vol * Db(Random.Range(-1.5f, 1.5f)));
        }

        void PlayBreath(AudioClip[] set, float vol)
        {
            var c = Pick(set);
            if (c == null || breath == null) return;
            breath.pitch = Random.Range(0.97f, 1.03f);
            breath.PlayOneShot(c, vol * Db(Random.Range(-1f, 1f)));
        }

        /// Random clip, never the same one twice in a row.
        AudioClip Pick(AudioClip[] set)
        {
            if (set == null || set.Length == 0) return null;
            int last;
            if (!lastIndex.TryGetValue(set, out last)) last = -1;
            int i = Random.Range(0, set.Length);
            if (set.Length > 1 && i == last) i = (i + 1 + Random.Range(0, set.Length - 1)) % set.Length;
            lastIndex[set] = i;
            return set[i];
        }

        static float Db(float db) { return Mathf.Pow(10f, db / 20f); }

        // ================================================================= surface detection

        NBSurface DetectSurface()
        {
            if (overrideSurface) return overrideSurfaceValue;
            RaycastHit hit;
            Vector3 o = transform.position + Vector3.up * rayStartHeight;
            if (!Physics.Raycast(o, Vector3.down, out hit, rayLength, groundMask, QueryTriggerInteraction.Ignore))
                return CurrentSurface;
            var col = hit.collider;
            int id = col.GetInstanceID();
            NBSurface s;
            if (surfaceCache.TryGetValue(id, out s)) return s;
            s = Classify(col);
            surfaceCache[id] = s;
            return s;
        }

        /// Clears the per-collider cache (call after renaming / re-materialising level geometry at runtime).
        public void ClearSurfaceCache() { surfaceCache.Clear(); }

        static NBSurface Classify(Collider col)
        {
            NBSurface s;
            if (col.sharedMaterial != null && Match(col.sharedMaterial.name, out s)) return s;
            var r = col.GetComponent<Renderer>();
            if (r != null && r.sharedMaterial != null && Match(r.sharedMaterial.name, out s)) return s;
            Transform t = col.transform;
            for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
            {
                if (Match(t.name, out s)) return s;
                if (!t.CompareTag("Untagged") && Match(t.tag, out s)) return s;
            }
            if (r == null)
            {
                var pr = col.GetComponentInParent<Renderer>();
                if (pr != null && pr.sharedMaterial != null && Match(pr.sharedMaterial.name, out s)) return s;
            }
            return NBSurface.Concrete;
        }

        static readonly string[][] Keys =
        {
            // order matters: a "Puddle_Concrete" is wet, a "MetalStairs" is metal
            new[] { "wet", "water", "puddle" },
            new[] { "metal", "grate", "grating", "stair", "steel", "iron", "catwalk" },
            new[] { "wood", "plank", "parquet", "board", "timber" },
            new[] { "tile", "terrazzo", "ceramic", "linoleum" },
            new[] { "asphalt", "road", "street", "pavement" },
            new[] { "gravel", "dirt", "debris", "rubble", "sand", "soil" },
            new[] { "concrete", "cement", "stone" },
        };
        static readonly NBSurface[] KeySurface = { NBSurface.Wet, NBSurface.Metal, NBSurface.Wood, NBSurface.Tile, NBSurface.Asphalt, NBSurface.Gravel, NBSurface.Concrete };

        static bool Match(string name, out NBSurface s)
        {
            s = NBSurface.Concrete;
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            for (int i = 0; i < Keys.Length; i++)
                for (int j = 0; j < Keys[i].Length; j++)
                    if (n.Contains(Keys[i][j])) { s = KeySurface[i]; return true; }
            return false;
        }

        // ================================================================= breathing (event driven)

        void UpdateBreathing(bool sprinting, bool crouching, float stamina01, float dt)
        {
            // exertion rises while sprinting and when stamina is low, recovers slowly
            float target = Mathf.Max(sprinting ? 0.55f + 0.45f * (1f - stamina01) : 0f, Mathf.Clamp01((1f - stamina01) * 1.15f - 0.1f));
            float rate = target > Exertion ? 0.35f : 0.1f;
            Exertion = Mathf.MoveTowards(Exertion, target, rate * dt);

            if (HoldingBreath || breath == null) return;
            float now = Time.time;
            bool scared = now < scaredUntil;
            bool exerted = Exertion > 0.18f;

            if (now < nextBreathTime) return;

            float quiet = crouching ? 0.7f : 1f;
            if (exerted)
            {
                wasExerted = true;
                float e = Exertion;
                // a full cycle (in + out + pause) gets shorter with effort: 2.6 s -> 0.95 s
                float cycle = Mathf.Lerp(2.6f, 0.95f, e) * Random.Range(0.9f, 1.1f);
                float vol = breathVolume * Mathf.Lerp(0.35f, 1f, e) * quiet;
                if (breathPhase == 0 && e > 0.85f && stamina01 < 0.12f && breathExhausted != null && breathExhausted.Length > 0 && (++cycleCount % 3) == 0)
                {
                    var c = Pick(breathExhausted);
                    breath.pitch = Random.Range(0.97f, 1.03f);
                    breath.PlayOneShot(c, vol);
                    nextBreathTime = now + c.length + Random.Range(0.05f, 0.2f);
                    return;
                }
                if (breathPhase == 0)
                {
                    var c = Pick(breathRunIn);
                    if (c != null) { breath.pitch = Random.Range(0.97f, 1.03f); breath.PlayOneShot(c, vol * Db(Random.Range(-1f, 1f))); }
                    float len = c != null ? c.length : 0.5f;
                    nextBreathTime = now + Mathf.Min(len, cycle * 0.45f) + Random.Range(0.0f, 0.06f);
                    breathPhase = 1;
                }
                else
                {
                    var c = Pick(breathRunOut);
                    if (c != null) { breath.pitch = Random.Range(0.97f, 1.03f); breath.PlayOneShot(c, vol * Db(Random.Range(-1f, 1f))); }
                    float len = c != null ? c.length : 0.55f;
                    nextBreathTime = now + Mathf.Max(len * 0.85f, cycle * 0.55f);
                    breathPhase = 0;
                }
                return;
            }

            if (scared)
            {
                var c = Pick(breathScared);
                if (c != null)
                {
                    breath.pitch = Random.Range(0.98f, 1.02f);
                    breath.PlayOneShot(c, breathVolume * 0.85f * quiet);
                    nextBreathTime = now + c.length + Random.Range(0.15f, 0.7f);
                }
                else nextBreathTime = now + 1f;
                return;
            }

            if (wasExerted)
            {
                // recovered: one last settling breath, then silence
                wasExerted = false;
                var c = Pick(breathCalm);
                if (c != null) { breath.pitch = 1f; breath.PlayOneShot(c, breathVolume * 0.55f * quiet); }
                nextBreathTime = now + 3f;
                breathPhase = 0;
                return;
            }
            nextBreathTime = now + 0.25f;
        }
    }
}
