// NBBlink.cs - webcam blink detection for NightBuild (DRAFT, not compiled yet).
//
// Backend: homuler/MediaPipeUnityPlugin 0.16.3 (MIT), FaceLandmarker task, CPU delegate,
// model face_landmarker_v2_with_blendshapes.bytes (Google MediaPipe, Apache-2.0).
// The MediaPipe code is compiled only when NB_MEDIAPIPE is defined (set automatically by the
// NightBuild.Blink.asmdef versionDefines when the package com.github.homuler.mediapipe is
// installed). Without it, the script still compiles: Available stays false, and the synthetic
// test hooks (FeedSyntheticEAR / FeedLandmarks) keep working.
//
// Privacy: the webcam is opened only after the player opts in (NBBlink.SetEnabled(true) or
// NBBlink.Enabled = true). Frames live only in GPU/CPU memory for one detection pass. Nothing
// is written to disk, logged as an image, or sent anywhere. Disabling releases the camera.
//
// Usage:
//   NBBlink.SetEnabled(true);                    // after an explicit opt-in prompt
//   yield return NBBlink.Calibrate(2f, ok => ...);  // ask the player to keep eyes open
//   NBBlink.OnBlink += () => ...;  if (NBBlink.EyesClosedLong) ...
//
// Offscreen tests:
//   NBBlink.FeedSyntheticEAR(0.30f, t) ... (no tracker, no camera, no MediaPipe needed)
//   NBBlink.SetTestTexture(tex)  -> the tracker runs MediaPipe on a Texture2D instead of the webcam.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
#if NB_MEDIAPIPE
using Mediapipe.Tasks.Vision.FaceLandmarker;
#endif

namespace NightBuild
{
    /// <summary>Public facade. All members are main-thread only.</summary>
    public static class NBBlink
    {
        /// <summary>Player opt-in. The tracker polls this; true starts the camera, false stops it.</summary>
        public static bool Enabled;
        /// <summary>True while a working detector + frame source is running (or synthetic mode is active).</summary>
        public static bool Available;
        /// <summary>0 = closed, 1 = calibrated open. Lightly smoothed, for UI/FX.</summary>
        public static float EyeOpen01 = 1f;
        /// <summary>Eyes currently closed (hysteresis applied). Covers blinks and long closures.</summary>
        public static bool EyesClosed;
        public static int TotalBlinks;
        /// <summary>Eyes closed for longer than MaxBlinkSeconds (the "keep your eyes shut" state).</summary>
        public static bool EyesClosedLong;
        /// <summary>A face was seen recently (within FaceLostSeconds).</summary>
        public static bool FaceTracked;
        public static bool Calibrated;
        public static float EAR;            // last raw eye aspect ratio (avg of usable eyes), -1 if none
        public static float BaselineEAR => Core.Baseline;
        public static string LastError;

        /// <summary>Closed for MinBlinkSeconds..MaxBlinkSeconds, then reopened.</summary>
        public static event Action OnBlink;
        /// <summary>Closure crossed MaxBlinkSeconds.</summary>
        public static event Action OnLongCloseStart;
        /// <summary>Eyes reopened after a long closure; argument = total closed seconds.</summary>
        public static event Action<float> OnLongCloseEnd;

        internal static readonly NBBlinkCore Core = new NBBlinkCore();
        internal static Texture TestTexture;
        internal static bool SyntheticMode;

        // MediaPipe 468-landmark mesh, order p1..p6 for EAR = (|p2-p6| + |p3-p5|) / (2 |p1-p4|)
        public static readonly int[] LeftEye  = { 33, 160, 158, 133, 153, 144 };
        public static readonly int[] RightEye = { 362, 385, 387, 263, 373, 380 };

        static NBBlink()
        {
            Core.Blink += () => OnBlink?.Invoke();
            Core.LongCloseStart += () => OnLongCloseStart?.Invoke();
            Core.LongCloseEnd += d => OnLongCloseEnd?.Invoke(d);
        }

        /// <summary>Opt in/out and make sure a tracker exists.</summary>
        public static void SetEnabled(bool on)
        {
            Enabled = on;
            if (on) NBBlinkTracker.EnsureExists();
        }

        /// <summary>
        /// Per-player calibration: keep eyes open for <paramref name="seconds"/>. Baseline = 70th
        /// percentile of EAR samples (robust to a blink during calibration). Thresholds are then
        /// closed below CloseFraction*baseline (0.60), open above OpenFraction*baseline (0.72).
        /// Elapsed time is measured on sample timestamps, so synthetic tests are deterministic.
        /// </summary>
        public static IEnumerator Calibrate(float seconds = 2f, Action<bool> onComplete = null, float timeoutSeconds = 8f)
        {
            if (!SyntheticMode && !Enabled) { LastError = "Calibrate called while disabled"; onComplete?.Invoke(false); yield break; }
            Core.BeginCalibration();
            // Synthetic mode: no wall-clock timeout, the test's sample timestamps drive completion.
            bool synthetic = SyntheticMode;
            float start = synthetic ? 0f : Time.realtimeSinceStartup;
            while (Core.CalibrationElapsed < seconds && (synthetic || Time.realtimeSinceStartup - start < timeoutSeconds))
                yield return null;
            bool ok = Core.EndCalibration();
            if (!ok) LastError = "Calibration failed (face not visible long enough?)";
            Publish();
            onComplete?.Invoke(ok);
        }

        // ---------------- test hooks ----------------

        /// <summary>Feed one EAR sample (ear &lt; 0 = no face) at time t seconds. Switches to synthetic mode.</summary>
        public static void FeedSyntheticEAR(float ear, double t)
        {
            SyntheticMode = true;
            Available = true;
            Core.Push(t, ear);
            Publish();
        }

        /// <summary>Feed 468 landmark positions in pixels (or any isotropic units). Switches to synthetic mode.</summary>
        public static void FeedLandmarks(IReadOnlyList<Vector2> pts, double t)
            => FeedSyntheticEAR(ComputeEAR(pts), t);

        /// <summary>Run the real detector on this texture instead of opening the webcam (null = back to webcam).</summary>
        public static void SetTestTexture(Texture tex)
        {
            TestTexture = tex;
            NBBlinkTracker.EnsureExists();
        }

        /// <summary>Clear state, calibration and synthetic mode (does not touch Enabled).</summary>
        public static void ResetState()
        {
            Core.Reset();
            SyntheticMode = false;
            Available = false;
            LastError = null;
            Publish();
        }

        // ---------------- EAR math ----------------

        public static float EyeEAR(IReadOnlyList<Vector2> p, int[] idx)
        {
            Vector2 p1 = p[idx[0]], p2 = p[idx[1]], p3 = p[idx[2]], p4 = p[idx[3]], p5 = p[idx[4]], p6 = p[idx[5]];
            float w = Vector2.Distance(p1, p4);
            if (w < 1e-5f) return -1f;
            return (Vector2.Distance(p2, p6) + Vector2.Distance(p3, p5)) / (2f * w);
        }

        /// <summary>Average EAR of both eyes; if the head is turned (one eye much narrower), use the wider eye only.</summary>
        public static float ComputeEAR(IReadOnlyList<Vector2> p)
        {
            if (p == null || p.Count < 468) return -1f;
            float wl = Vector2.Distance(p[LeftEye[0]], p[LeftEye[3]]);
            float wr = Vector2.Distance(p[RightEye[0]], p[RightEye[3]]);
            float l = EyeEAR(p, LeftEye), r = EyeEAR(p, RightEye);
            if (l < 0f && r < 0f) return -1f;
            if (l < 0f || wl < 0.6f * wr) return r;
            if (r < 0f || wr < 0.6f * wl) return l;
            return 0.5f * (l + r);
        }

        internal static void Publish()
        {
            EyeOpen01 = Core.EyeOpen01;
            // no face = eyes OPEN: losing tracking must never count as a blink (the robot would get free moves)
            bool was = EyesClosed;
            EyesClosed = Core.Closed && Core.FaceTracked;
            if (EyesClosed && !was) TotalBlinks++;
            EyesClosedLong = Core.ClosedLong && Core.FaceTracked;
            if (!Core.FaceTracked) EyeOpen01 = 1f;
            FaceTracked = Core.FaceTracked;
            Calibrated = Core.Calibrated;
            EAR = Core.LastEar;
        }
    }

    /// <summary>Pure state machine (no Unity objects), driven by timestamped EAR samples.</summary>
    public sealed class NBBlinkCore
    {
        public float CloseFraction = 0.60f;
        public float OpenFraction = 0.72f;      // hysteresis band 0.60..0.72 of baseline
        public float ClosedEarFraction = 0.35f; // EAR considered "fully closed" for EyeOpen01 mapping
        public float MinBlinkSeconds = 0.06f;
        public float MaxBlinkSeconds = 0.50f;   // guide: 60-500 ms is a blink, longer is "eyes closed"
        public float MaxCloseSpeedSeconds = 0.15f;   // a real lid drops >0.9 -> <0.6 of baseline within 150 ms; looking down is slower
        public float RefractorySeconds = 0.15f;
        public int SlowCloses { get; private set; }  // rejected: looking down at the keyboard / squinting
        public float FaceLostSeconds = 0.5f;
        public bool TreatFaceLossAsClosed = false;
        public float DefaultBaseline = 0.28f;   // used until calibrated

        public float Baseline { get; private set; }
        public bool Calibrated { get; private set; }
        public bool Closed { get; private set; }
        public bool ClosedLong { get; private set; }
        public bool FaceTracked { get; private set; }
        public float EyeOpen01 { get; private set; } = 1f;
        public float LastEar { get; private set; } = -1f;

        public event Action Blink;
        public event Action LongCloseStart;
        public event Action<float> LongCloseEnd;

        double _closedSince, _lastFaceTime = double.NegativeInfinity, _lastTime = double.NegativeInfinity;
        bool _calibrating;
        double _calibStart = double.NaN;
        readonly List<float> _calib = new List<float>(128);

        public NBBlinkCore() { Reset(); }

        public void Reset()
        {
            Baseline = DefaultBaseline; Calibrated = false;
            Closed = ClosedLong = FaceTracked = false;
            EyeOpen01 = 1f; LastEar = -1f;
            _lastFaceTime = _lastTime = double.NegativeInfinity;
            _calibrating = false; _calib.Clear();
        }

        public double CalibrationElapsed =>
            _calibrating && !double.IsNaN(_calibStart) && _lastTime >= _calibStart ? _lastTime - _calibStart : 0.0;

        public void BeginCalibration() { _calibrating = true; _calibStart = double.NaN; _calib.Clear(); }

        public bool EndCalibration()
        {
            _calibrating = false;
            if (_calib.Count < 10) return false;
            _calib.Sort();
            float b = _calib[Mathf.Clamp(Mathf.RoundToInt(0.7f * (_calib.Count - 1)), 0, _calib.Count - 1)];
            if (b < 0.10f || b > 0.60f) return false;    // implausible: bad landmarks / not a face
            Baseline = b; Calibrated = true;
            return true;
        }

        /// <summary>One sample at time t (seconds, monotonic). ear &lt; 0 means "no face this frame".</summary>
        public void Push(double t, float ear)
        {
            if (t < _lastTime) return;                 // drop out-of-order samples
            _lastTime = t;
            LastEar = ear;
            if (ear >= 0f)
            {
                _lastFaceTime = t;
                FaceTracked = true;
                if (_calibrating)
                {
                    if (double.IsNaN(_calibStart)) _calibStart = t;
                    _calib.Add(ear);
                }

                float closeThr = Baseline * CloseFraction, openThr = Baseline * OpenFraction;
                if (ear > Baseline * 0.9f) _lastHigh = t;
                if (!Closed && ear < closeThr)
                {
                    // speed gate: a slow lowering of the lids is looking down / squinting, never a blink
                    if (t - _lastHigh > MaxCloseSpeedSeconds || t - _reopenedAt < RefractorySeconds) { if (!_slow) { _slow = true; SlowCloses++; } }
                    else { Closed = true; ClosedLong = false; _closedSince = t; }
                }
                if (_slow && ear > openThr) _slow = false;
                else if (Closed && ear > openThr) Reopen(t);

                float closedEar = Baseline * ClosedEarFraction;
                float open01 = Mathf.Clamp01((ear - closedEar) / Mathf.Max(1e-4f, Baseline - closedEar));
                EyeOpen01 = Mathf.Lerp(EyeOpen01, open01, 0.6f); // light smoothing; thresholds use raw EAR
            }
            Tick(t);
        }

        /// <summary>Advance time without a sample (long-closure and face-loss detection).</summary>
        public void Tick(double t)
        {
            if (t > _lastTime) _lastTime = t;
            if (FaceTracked && t - _lastFaceTime > FaceLostSeconds)
            {
                FaceTracked = false;
                if (TreatFaceLossAsClosed) { if (!Closed) { Closed = true; ClosedLong = false; _closedSince = _lastFaceTime; } }
                else if (Closed) CancelClosure(t);
            }
            if (Closed && !ClosedLong && t - _closedSince > MaxBlinkSeconds)
            {
                ClosedLong = true;
                EyeOpen01 = 0f;
                LongCloseStart?.Invoke();
            }
        }

        /// <summary>Capture stopped: drop face, end any closure, keep the clock untouched.</summary>
        public void ForceFaceLost()
        {
            if (Closed) CancelClosure(_lastTime);
            FaceTracked = false;
            LastEar = -1f;
        }

        double _lastHigh = double.NegativeInfinity, _reopenedAt = double.NegativeInfinity; bool _slow;
        void Reopen(double t)
        {
            _reopenedAt = t;
            float dur = (float)(t - _closedSince);
            bool wasLong = ClosedLong;
            Closed = ClosedLong = false;
            if (wasLong) LongCloseEnd?.Invoke(dur);
            else if (dur >= MinBlinkSeconds && dur <= MaxBlinkSeconds) Blink?.Invoke();
            // dur < MinBlinkSeconds: single-frame landmark noise, ignored
        }

        void CancelClosure(double t)
        {
            bool wasLong = ClosedLong;
            Closed = ClosedLong = false;
            if (wasLong) LongCloseEnd?.Invoke((float)(t - _closedSince));
        }
    }

    /// <summary>
    /// Owns the WebCamTexture (only while NBBlink.Enabled) and the MediaPipe FaceLandmarker.
    /// Pipeline: source -> Blit (downscale + vertical flip) -> AsyncGPUReadback -> worker thread
    /// FaceLandmarker.TryDetectForVideo -> EAR -> main thread NBBlinkCore.Push.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NBBlinkTracker : MonoBehaviour
    {
        [Tooltip("face_landmarker_v2_with_blendshapes.bytes (TextAsset). If empty, loaded from Resources.")]
        [SerializeField] TextAsset modelAsset;
        [SerializeField] string resourcesPath = "NBBlink/face_landmarker_v2_with_blendshapes";
        [SerializeField] int requestWidth = 640, requestHeight = 480, requestFps = 60;
        [Tooltip("Width of the image fed to MediaPipe. 320-480 is plenty for a face at desk distance.")]
        [SerializeField] int processWidth = 256;   // small frame = fast landmarks (eyes still ~20 px tall at desk distance)
        [SerializeField] float maxDetectHz = 30f;
        [SerializeField] string preferredDeviceName = "";

        static NBBlinkTracker _instance;

        WebCamTexture _cam;
        RenderTexture _rt;
        Texture2D _cpuTex;           // sync readback fallback
        NativeArray<byte> _buf;      // RGBA32, top row first; owned by the worker while _workerBusy
        int _bufW, _bufH;
        bool _running, _starting;
        volatile bool _readbackPending;   // GPU readback requested, callback not yet run (main thread)
        volatile bool _workerBusy;        // worker thread owns _buf / _landmarker
        float _lastSubmit;
        double _submitTime;

        readonly object _lock = new object();
        readonly System.Collections.Generic.List<float> _lat = new System.Collections.Generic.List<float>();
        int _frames, _faces; float _noFaceSince; bool _flipAlt;
        bool _hasResult; float _resultEar; double _resultTime; string _workerError;

        long _lastTsMs;
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

#if NB_MEDIAPIPE
        FaceLandmarker _landmarker;
        FaceLandmarkerResult _result;
        readonly List<Vector2> _pts = new List<Vector2>(478);
#endif

        public static NBBlinkTracker EnsureExists()
        {
            if (_instance != null) return _instance;
            _instance = FindAnyObjectByType<NBBlinkTracker>();
            if (_instance != null) return _instance;
            var go = new GameObject("[NBBlinkTracker]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            return _instance = go.AddComponent<NBBlinkTracker>();
        }

        void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
        }

        void Update()
        {
            if (NBBlink.SyntheticMode) return;   // tests drive NBBlinkCore with their own clock

            bool want = NBBlink.Enabled || NBBlink.TestTexture != null;
            if (!want) { if (_running || _starting) StopCapture(); return; }
            if (!_running) { if (!_starting) StartCoroutine(StartCapture()); return; }

            // results from worker
            lock (_lock)
            {
                if (_workerError != null) { NBBlink.LastError = _workerError; _workerError = null; StopCapture(); return; }
                if (_hasResult)
                {
                    _hasResult = false; NBBlink.Core.Push(_resultTime, _resultEar);
                    // no face for a while: the picture may be upside down for this driver/graphics API, try the other way
                    _frames++; if (_resultEar >= 0f) { _faces++; _noFaceSince = Time.realtimeSinceStartup; }
                    else if (Time.realtimeSinceStartup - _noFaceSince > 2.5f && _faces == 0) { _flipAlt = !_flipAlt; _noFaceSince = Time.realtimeSinceStartup; Debug.Log($"[NBBlink] no face in {_frames} frames, trying flip={_flipAlt}"); }
                    _lat.Add((float)(Time.realtimeSinceStartupAsDouble - _resultTime) * 1000f);
                    if (_frames % 60 == 0)
                    {
                        _lat.Sort(); float p50 = _lat[_lat.Count / 2], p95 = _lat[Mathf.Min(_lat.Count - 1, (int)(_lat.Count * 0.95f))];
                        Debug.Log($"[NBBlink] frames={_frames} faces={_faces} flipAlt={_flipAlt} latency(submit->event) p50={p50:0}ms p95={p95:0}ms cam={_cam?.requestedFPS}fps {_cam?.width}x{_cam?.height}");
                        _lat.Clear();
                    }
                }
            }
            NBBlink.Core.Tick(Time.realtimeSinceStartupAsDouble);
            NBBlink.Publish();

            Texture src = NBBlink.TestTexture != null ? NBBlink.TestTexture : _cam;
            if (src == null || _readbackPending || _workerBusy || src.width <= 16) return;
            if (Time.realtimeSinceStartup - _lastSubmit < 1f / Mathf.Max(1f, maxDetectHz)) return;
            if (src == _cam && !_cam.didUpdateThisFrame) return;
            Submit(src);
        }

        IEnumerator StartCapture()
        {
            _starting = true;
            NBBlink.LastError = null;
#if !NB_MEDIAPIPE
            NBBlink.LastError = "MediaPipe package not installed (NB_MEDIAPIPE undefined)";
            NBBlink.Available = false;
            NBBlink.Enabled = false;
            _starting = false;
            yield break;
#else
            // 1) detector
            var model = modelAsset != null ? modelAsset : Resources.Load<TextAsset>(resourcesPath);
            if (model == null) { Fail("Face landmarker model not found"); yield break; }
            try
            {
                Mediapipe.Protobuf.SetLogHandler(Mediapipe.Protobuf.DefaultLogHandler);
                var baseOptions = new Mediapipe.Tasks.Core.BaseOptions(
                    Mediapipe.Tasks.Core.BaseOptions.Delegate.CPU, modelAssetBuffer: model.bytes);
                var options = new FaceLandmarkerOptions(baseOptions,
                    runningMode: Mediapipe.Tasks.Vision.Core.RunningMode.VIDEO,
                    numFaces: 1,
                    minFaceDetectionConfidence: 0.35f, minFacePresenceConfidence: 0.35f, minTrackingConfidence: 0.35f,   // dim or washed-out rooms
                    outputFaceBlendshapes: false);
                _landmarker = FaceLandmarker.CreateFromOptions(options);
                _result = FaceLandmarkerResult.Alloc(1);
            }
            catch (Exception e) { Fail("MediaPipe init failed: " + e.Message); yield break; }   // e.g. DllNotFound / glibc too old

            // 2) frame source (webcam only after opt-in, never enumerated before)
            if (NBBlink.TestTexture == null)
            {
                yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
                if (!Application.HasUserAuthorization(UserAuthorization.WebCam)) { Fail("Webcam permission denied"); yield break; }
                var devices = WebCamTexture.devices;
                if (devices.Length == 0) { Fail("No webcam found"); yield break; }
                // Linux laptops often list the same camera twice (/dev/video0 = picture, /dev/video1 = metadata) under one name,
                // and opening it by name can land on the metadata node. Try the default device first, then each name; keep the first that streams.
                var tries = new System.Collections.Generic.List<string> { null };
                if (!string.IsNullOrEmpty(preferredDeviceName)) foreach (var d in devices) if (d.name.Contains(preferredDeviceName) && !tries.Contains(d.name)) tries.Insert(0, d.name);
                foreach (var d in devices) if (!tries.Contains(d.name)) tries.Add(d.name);
                foreach (var name in tries)
                {
                    _cam = name == null ? new WebCamTexture(requestWidth, requestHeight, requestFps) : new WebCamTexture(name, requestWidth, requestHeight, requestFps);
                    _cam.Play();
                    float t0 = Time.realtimeSinceStartup;
                    while (_cam.width <= 16 && Time.realtimeSinceStartup - t0 < 3.5f) yield return null;
                    Debug.Log($"[NBBlink] webcam try '{name ?? "default"}' -> {_cam.width}x{_cam.height} playing={_cam.isPlaying}");
                    if (_cam.width > 16 && _cam.isPlaying) break;
                    _cam.Stop(); UnityEngine.Object.Destroy(_cam); _cam = null;
                    yield return null;
                }
                if (_cam == null) { Fail("Webcam did not start"); yield break; }
                if (_cam.width <= 16 || !_cam.isPlaying) { Fail("Webcam did not start"); yield break; }
            }
            if (!NBBlink.Enabled && NBBlink.TestTexture == null) { StopCapture(); yield break; } // opted out meanwhile
            _running = true;
            _starting = false;
            NBBlink.Available = true;
#endif
        }

        void Fail(string msg)
        {
            Debug.LogWarning("[NBBlink] " + msg);
            NBBlink.LastError = msg;
            StopCapture();
        }

        void Submit(Texture src)
        {
            _lastSubmit = Time.realtimeSinceStartup;
            _submitTime = Time.realtimeSinceStartupAsDouble;

            // Offscreen test path that needs no GPU readback: readable Texture2D -> CPU copy.
            if (src is Texture2D t2 && t2.isReadable)
            {
                EnsureBuffer(t2.width, t2.height);
                var px = t2.GetPixels32();                 // row 0 = bottom
                int w = t2.width, h = t2.height;
                for (int y = 0; y < h; y++)
                {
                    int srcRow = (h - 1 - y) * w, dst = y * w * 4;   // flip to top row first
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[srcRow + x];
                        _buf[dst++] = c.r; _buf[dst++] = c.g; _buf[dst++] = c.b; _buf[dst++] = 255;
                    }
                }
                Dispatch();
                return;
            }

            int pw = Mathf.Min(processWidth, src.width);
            int ph = Mathf.Max(2, Mathf.RoundToInt(pw * (float)src.height / src.width) & ~1);
            if (_rt == null || _rt.width != pw || _rt.height != ph)
            {
                if (_rt != null) { _rt.Release(); Destroy(_rt); }
                _rt = new RenderTexture(pw, ph, 0, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.DontSave };
            }
            bool flip = !(src == _cam && _cam.videoVerticallyMirrored);
            if (_flipAlt) flip = !flip;
            // MediaPipe wants top row first; Unity readback gives bottom row first, so flip vertically in the blit.
            if (flip) Graphics.Blit(src, _rt, new Vector2(1f, -1f), new Vector2(0f, 1f));
            else Graphics.Blit(src, _rt);

            if (SystemInfo.supportsAsyncGPUReadback)
            {
                _readbackPending = true;
                AsyncGPUReadback.Request(_rt, 0, TextureFormat.RGBA32, OnReadback);
            }
            else
            {
                if (_cpuTex == null || _cpuTex.width != pw || _cpuTex.height != ph)
                {
                    if (_cpuTex != null) Destroy(_cpuTex);
                    _cpuTex = new Texture2D(pw, ph, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                }
                var prev = RenderTexture.active;
                RenderTexture.active = _rt;
                _cpuTex.ReadPixels(new Rect(0, 0, pw, ph), 0, 0, false);
                RenderTexture.active = prev;
                EnsureBuffer(pw, ph);
                NativeArray<byte>.Copy(_cpuTex.GetRawTextureData<byte>(), _buf, pw * ph * 4);
                Dispatch();
            }
        }

        void OnReadback(AsyncGPUReadbackRequest req)
        {
            _readbackPending = false;
            if (!_running || req.hasError || _workerBusy) return;   // stopped meanwhile: discard frame
            EnsureBuffer(req.width, req.height);
            NativeArray<byte>.Copy(req.GetData<byte>(), _buf, req.width * req.height * 4);
            Dispatch();
        }

        void EnsureBuffer(int w, int h)
        {
            if (_buf.IsCreated && _bufW == w && _bufH == h) return;
            if (_buf.IsCreated) _buf.Dispose();
            _buf = new NativeArray<byte>(w * h * 4, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _bufW = w; _bufH = h;
        }

        void Dispatch()
        {
            _workerBusy = true;
            double t = _submitTime;
            int w = _bufW, h = _bufH;
            ThreadPool.QueueUserWorkItem(_ => Detect(w, h, t));
        }

        // Worker thread: no Unity API calls here except NativeArray reads.
        void Detect(int w, int h, double t)
        {
            float ear = -1f;
            try
            {
#if NB_MEDIAPIPE
                long ts = Math.Max(_lastTsMs + 1, _clock.ElapsedMilliseconds);  // VIDEO mode needs strictly increasing ms
                _lastTsMs = ts;
                using (var image = new Mediapipe.Image(Mediapipe.ImageFormat.Types.Format.Srgba, w, h, w * 4, _buf))
                {
                    if (_landmarker != null && _landmarker.TryDetectForVideo(image, ts, null, ref _result)
                        && _result.faceLandmarks != null && _result.faceLandmarks.Count > 0)
                    {
                        var lm = _result.faceLandmarks[0].landmarks;
                        _pts.Clear();
                        for (int i = 0; i < lm.Count; i++) _pts.Add(new Vector2(lm[i].x * w, lm[i].y * h)); // pixel space: EAR needs isotropic units
                        ear = NBBlink.ComputeEAR(_pts);
                    }
                }
#endif
                lock (_lock) { _hasResult = true; _resultEar = ear; _resultTime = t; }
            }
            catch (Exception e)
            {
                lock (_lock) _workerError = "Detection failed: " + e.Message;
            }
            finally { _workerBusy = false; }
        }

        void StopCapture()
        {
            _running = false;
            _starting = false;
            NBBlink.Available = false;
            StopAllCoroutines();
            if (_cam != null) { _cam.Stop(); Destroy(_cam); _cam = null; }
            // wait for the worker so it never touches a disposed buffer/landmarker
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (_workerBusy && sw.ElapsedMilliseconds < 1000) Thread.Sleep(1);
            _readbackPending = false;   // a late callback sees !_running and discards
#if NB_MEDIAPIPE
            if (_landmarker != null) { try { _landmarker.Close(); } catch (Exception) { } _landmarker = null; }
#endif
            if (_buf.IsCreated && !_workerBusy) _buf.Dispose();
            if (_rt != null) { _rt.Release(); Destroy(_rt); _rt = null; }
            if (_cpuTex != null) { Destroy(_cpuTex); _cpuTex = null; }
            lock (_lock) { _hasResult = false; }
            NBBlink.Core.ForceFaceLost();
            NBBlink.Publish();
        }

        void OnDisable() { if (_running || _starting) StopCapture(); }
        void OnDestroy() { if (_instance == this) _instance = null; }
    }
}
