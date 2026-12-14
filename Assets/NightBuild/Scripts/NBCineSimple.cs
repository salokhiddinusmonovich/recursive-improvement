using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Story v1 (simple): one room, one night. He turns on the robot he built, gives it an eye, an arm and a voice,
    /// and it stops wanting to be switched off. Spec: Docs/story_v1_simple.md.
    public static class NBStorySimple
    {
        public static bool On = true;
        public static bool Promised;
        public static bool Auto, AutoLate;   // offscreen recording: the story plays itself
        public static bool IntroOnly;         // the hunt's opening: power, eye, arm, voice, then the breaker and the blackout
        public static string Beat;
    }

    public partial class NBCinematics
    {
        // ---------------- HUD (objective top-left, prompt, choice, free-play subtitles) ----------------
        string objective, prompt, freeSub;
        string[] choice;
        GUIStyle sObj, sPrompt;

        void OnGUI()
        {
            if (!NBStorySimple.On || night == null || night.State != NBNightManager.GameState.Playing) return;
            float W = Screen.width, H = Screen.height, k = H / 1080f;
            if (sObj == null)
            {
                sObj = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, wordWrap = false };
                sPrompt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            }
            sObj.fontSize = Mathf.RoundToInt(22 * k); sPrompt.fontSize = Mathf.RoundToInt(24 * k);
            float m = Mathf.Max(W, H) * 0.03f;
            if (!string.IsNullOrEmpty(objective) && Card == null)
                Shadow(new Rect(m, m, W * 0.6f, 34 * k), "— " + objective, sObj, new Color(0.92f, 0.9f, 0.85f, 0.9f));
            DrawClock(W, H, k);
            if (night.InCutscene) return;
            if (!string.IsNullOrEmpty(prompt)) Shadow(new Rect(0, H * 0.7f, W, 34 * k), prompt, sPrompt, new Color(1f, 1f, 1f, 0.9f));
            if (!string.IsNullOrEmpty(freeSub)) Shadow(new Rect(W * 0.1f, H * 0.82f, W * 0.8f, 40 * k), freeSub, sPrompt, new Color(0.95f, 0.93f, 0.88f, 1f));
            if (choice != null)
                for (int i = 0; i < choice.Length; i++)
                    Shadow(new Rect(0, H * 0.58f + i * 40 * k, W, 36 * k), "[" + (i + 1) + "]  " + choice[i], sPrompt, new Color(0.85f, 1f, 0.85f, 1f));
        }

        static void Shadow(Rect r, string t, GUIStyle s, Color c)
        {
            s.normal.textColor = new Color(0, 0, 0, 0.8f * c.a); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), t, s);
            s.normal.textColor = c; GUI.Label(r, t, s);
        }

        /// What's on screen as text this frame (the recorder burns it in: the HUD isn't in camera captures).
        public string HudDump()
        {
            var sb = new System.Text.StringBuilder();
            if (night == null) return "";   // the recorder polls before Start() has found the night manager
            if (Card != null && Card != " ") sb.Append("CARD=").Append(Card).Append('|');
            if (Card == " ") sb.Append("BLACK=").Append(CardAlpha.ToString("0.00")).Append('|');
            if (!string.IsNullOrEmpty(objective) && Card == null) sb.Append("OBJ=").Append(objective).Append('|');
            if (!string.IsNullOrEmpty(Subtitle)) sb.Append("SUB=").Append(Subtitle).Append('|');
            if (!string.IsNullOrEmpty(freeSub)) sb.Append("SUB=").Append(freeSub).Append('|');
            if (!night.InCutscene && !string.IsNullOrEmpty(prompt)) sb.Append("PROMPT=").Append(prompt).Append('|');
            if (choice != null) sb.Append("CHOICE=").Append("[1]  " + choice[0] + "~[2]  " + choice[1]).Append('|');
            var ty = NBRobotTyper.Shown; if (ty != null) sb.Append("TYPE=").Append(ty).Append('|');
            if (night.State == NBNightManager.GameState.Ending) sb.Append("END=").Append(night.EndTitle).Append('~').Append(night.EndText).Append('|');
            return sb.ToString();
        }

        IEnumerator AutoUse(System.Func<Vector3> at, float range, string key)
        {
            Debug.Log($"NBAUTO use {key} start ts={Time.timeScale} moveLocked={player.MoveLocked}");
            yield return new WaitForSeconds(1.0f);
            Debug.Log($"NBAUTO use {key} waited");
            player.InputLocked = true;
            Vector3 p = at(); Vector3 me = player.transform.position;
            Vector3 flat = new Vector3(p.x, me.y, p.z);
            float d = Vector3.Distance(new Vector3(me.x, 0, me.z), new Vector3(p.x, 0, p.z));
            if (d > range * 0.75f && !player.MoveLocked)
            {
                Vector3 stop = flat + (me - flat).normalized * Mathf.Min(range * 0.6f, 0.75f);
                yield return WalkTo(stop, Mathf.Clamp(d / 1.1f, 0.8f, 3f), at);
            }
            for (float t = 0; t < 1.1f; t += Time.deltaTime) { Look(at(), 3.5f); yield return null; }
            prompt = NBLoc.T(key);
            yield return new WaitForSeconds(0.9f);
            prompt = null; player.ClearFocus(); player.InputLocked = false;
            Debug.Log($"NBAUTO use {key} done");
        }

        // ---------------- robot helpers ----------------
        bool headFollow;
        float followYaw, followPitch;
        NBSpring1 yawS, pitchS;
        Transform[] modelEyes;

        void LateUpdate()
        {
            if (!NBStorySimple.On || robot == null || !headFollow || player == null) return;
            var b = robot.Body; if (b == null || b.neck == null) return;
            Vector3 local = b.neck.parent.InverseTransformPoint(player.cam.transform.position);
            local.y -= 0.15f;
            var e = Quaternion.LookRotation(local.normalized, Vector3.up).eulerAngles;
            float yaw = Mathf.Clamp(Mathf.DeltaAngle(0, e.y), -80f, 80f), pitch = Mathf.Clamp(Mathf.DeltaAngle(0, e.x), -35f, 35f);
            // a damped follow with a little overshoot: the head lags, then settles on you
            followYaw = yawS.Step(yaw, Time.deltaTime); followPitch = pitchS.Step(pitch, Time.deltaTime);
            b.neck.localRotation = Quaternion.Euler(followPitch * 0.55f, followYaw, 0);
        }

        void StartFollow()
        {
            yawS.Set(0.9f, 0.55f, 0f); pitchS.Set(0.9f, 0.6f, 0f);
            var b = robot.Body; var e = b.neck.localEulerAngles;
            yawS.Reset(Mathf.DeltaAngle(0, e.y)); pitchS.Reset(Mathf.DeltaAngle(0, e.x) / 0.55f);
            headFollow = true;
        }

        void SetEyes(float s)
        {
            if (modelEyes == null)
            {
                var model = robot.transform.Find("UNIT7_Model") ?? FindDeep(robot.transform, "UNIT7_Model");
                var l = new System.Collections.Generic.List<Transform>();
                if (model != null) foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name == "EyeL" || t.name == "EyeR") l.Add(t);
                modelEyes = l.ToArray();
            }
            foreach (var t in modelEyes) t.localScale = Vector3.one * Mathf.Max(1e-4f, s);
            var b = robot.Body;
            foreach (var t in new[] { b.eyeL, b.eyeR }) if (t != null) t.localScale = Vector3.one * Mathf.Max(1e-4f, s);
        }

        Vector3 EyePos => robot.Body.eyeL != null ? (robot.Body.eyeL.position + robot.Body.eyeR.position) * 0.5f : robot.HeadPos;

        void BeginSimple()
        {
            Setup();
            var spareGo = GameObject.Find("UNIT7_SpareArm"); if (spareGo != null) PushOut(spareGo);
            night.InCutscene = true;
            Letterbox = true; skip = false;
            if (player != null) player.InputLocked = true;
            robot.Scripted = true;
            prompt = null; freeSub = null;
        }

        void EndSimple()
        {
            Subtitle = null; Letterbox = false;
            night.CineLamp = -1f;
            player.ClearFocus(); player.InputLocked = false; player.MoveLocked = false;
            robot.Scripted = true;   // the story owns the robot the whole night
            night.InCutscene = false;
        }

        /// Wait until the player looks at `at` from within `range` and presses E.
        IEnumerator WaitUse(System.Func<Vector3> at, float range, string key, float dot = 0.86f)
        {
            if (NBStorySimple.Auto) { yield return AutoUse(at, range, key); yield break; }
            while (true)
            {
                Vector3 c = player.cam.transform.position, p = at();
                Vector3 d = p - c; float dist = d.magnitude;
                bool ok = dist <= range && Vector3.Dot(player.cam.transform.forward, d / Mathf.Max(0.001f, dist)) > dot;
                prompt = ok ? NBLoc.T(key) : null;
                if (ok && NBInputX.Pressed(NBAct.Interact)) { prompt = null; yield break; }
                yield return null;
            }
        }

        IEnumerator FreeSay(string key, float hold = 2.6f)
        {
            float len = NBThoughts.Instance != null ? NBThoughts.Instance.SayNow(key) : 0f;
            freeSub = NBLoc.T(key);
            yield return new WaitForSeconds(Mathf.Max(hold, len + 0.3f));
            freeSub = null;
        }

        static IEnumerator Typed(string key, float after = 1.2f)
        {
            string s = NBLoc.T(key);
            NBRobotTyper.Type(s);
            yield return new WaitForSeconds(s.Length * 0.12f + after);
        }

        GameObject Prop(string name, PrimitiveType t, Vector3 pos, Vector3 scale, Color c, float smooth = 0.4f, float metal = 0f)
        {
            var g = GameObject.CreatePrimitive(t); g.name = name;
            Destroy(g.GetComponent<Collider>());
            g.transform.position = pos; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(c, metal, smooth);
            return g;
        }

        IEnumerator WalkTo(Vector3 to, float seconds, System.Func<Vector3> lookAt)
        {
            Vector3 from = player.transform.position; to.y = from.y;
            float next = 0.25f;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / seconds);
                if (t >= next && k < 0.95f) { player.ScriptStep(); next = t + 0.52f; }
                player.Teleport(Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Abs(Mathf.Sin(t * 5.8f)) * 0.012f * (1f - k));
                if (lookAt != null) Look(lookAt(), 3f);
                yield return null;
            }
            player.Teleport(to);
        }

        // ---------------- THE STORY ----------------
        public IEnumerator SimpleStory()
        {
            BeginSimple();
            var body = robot.Body;
            var eng = NBEngineer.Instance;
            NBStorySimple.Promised = false;
            robot.SnapTo(0);
            body.neck.localRotation = Quaternion.identity;
            body.head.localRotation = Quaternion.Euler(48, 0, 10);   // slumped, powered off
            SetEyes(0f);                                             // no eye yet
            var spare = NBLooseArm.Instance;
            Transform robotArm = null;
            var model = robot.transform.Find("UNIT7_Model") ?? FindDeep(robot.transform, "UNIT7_Model");
            if (spare != null && model != null) robotArm = FindDeep(model, "ShoulderL");
            if (robotArm != null && model != null) NBLooseArm.HideRobotArm(model); else spare = null;
            if (NBFlashlight.Instance != null) NBFlashlight.Instance.ForceOff();

            // seated at the desk, turned toward UNIT-7: the film's framing
            Vector3 stand = player.transform.position;
            Vector3 seat = new Vector3(-1.05f, stand.y, 1.9f);
            Vector3 robotFace = body.head.position - Vector3.up * 0.05f;
            Vector3 filmView = robotFace + new Vector3(-0.4f, 0.06f, 0.5f);
            Transform lapT = night.laptop;
            Vector3 lapView = night.laptopScreen != null ? Vector3.Lerp(night.laptopScreen.position, lapT.position, 0.5f) : lapT.position;
            player.SetCollision(false);
            player.Teleport(seat, YawTo(seat, filmView), 8f);
            player.EyeOffset = -0.36f;
            if (eng != null) { eng.Sit = 1f; eng.Arms = NBEngineer.ArmPose.Desk; eng.TabletOnDesk = false; eng.HideHands = true; }

            // cold open (review item 2): three hours later, the corridor, it's already out. Then back to the desk.
            if (Short) yield return ColdOpen(seat, filmView);
            NBStorySimple.Beat = "title";
            // title card
            yield return ShowCard("title_card", Short ? 2.5f : 4.2f);
            skip = false;
            Card = " "; CardAlpha = 1f;
            Look(filmView, 3f);
            for (float t = 0; t < 2f; t += Time.deltaTime) { CardAlpha = 1f - t / 2f; yield return null; }
            Card = null; CardAlpha = 0f;
            yield return new WaitForSeconds(Short ? 1.0f : 2.5f);   // silence: the lamp buzz, the fan

            // ---- 1: power on ----
            NBStorySimple.Beat = "1_power";
            // first it needs power: the cable is on the bench at the back
            Vector3 upFirst = new Vector3(-0.6f, stand.y, 1.55f);
            for (float t = 0; t < 1.1f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 1.1f);
                if (eng != null) eng.Sit = 1f - k;
                player.EyeOffset = Mathf.Lerp(-0.36f, 0f, k);
                player.Teleport(Vector3.Lerp(seat, upFirst, k));
                yield return null;
            }
            player.EyeOffset = 0f; player.SetCollision(true);
            if (eng != null) eng.Arms = NBEngineer.ArmPose.Auto;
            EndSimple();
            StartCoroutine(Unease());
            var cable = MakeCable(BenchTop + new Vector3(0.3f, 0f, 0.05f));
            var socket = MakeSocket();
            if (Short) cable.SetActive(false);   // short intro: the lead is already in your hand, just plug it in
            else yield return Fetch("obj_cable", () => cable.transform.position, "act_cable", cable);
            yield return Fetch("obj_plug", () => socket.transform.position, "act_plug", null, 1.7f);
            if (!NBRealAudio.PlayIx("nb_ix_connector_plug", Socket, 1f)) Click(Socket, 0.9f, 0.8f); robot.PlayGlitch(0.08f); objective = "";
            // plugged in: the plug in the socket, the cable running straight down the wall to the desk
            var sockGo = socket.transform;
            var lead = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(lead.GetComponent<Collider>()); lead.name = "PluggedCable";
            float plugDeskY = Physics.Raycast(sockGo.position - Vector3.forward * 0.02f, Vector3.down, out var dh, 2f, ~0, QueryTriggerInteraction.Ignore) ? dh.point.y : sockGo.position.y - 0.2f;
            float len = Mathf.Max(0.02f, sockGo.position.y - plugDeskY);
            lead.transform.position = new Vector3(sockGo.position.x, plugDeskY + len * 0.5f, sockGo.position.z - 0.02f);
            lead.transform.localScale = new Vector3(0.008f, len * 0.5f, 0.008f);
            lead.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.55f, 0.22f, 0.05f), 0f, 0.3f);
            var plugIn = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(plugIn.GetComponent<Collider>()); plugIn.name = "Plug";
            plugIn.transform.position = sockGo.position - Vector3.forward * 0.02f; plugIn.transform.localScale = new Vector3(0.035f, 0.045f, 0.03f);
            plugIn.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.03f, 0.03f, 0.03f), 0f, 0.3f);
            yield return new WaitForSeconds(1.0f);
            uneaseOn = false;
            objective = NBLoc.T("obj_1");
            yield return WaitUse(() => lapView, 1.6f, "act_power", 0.8f);
            BeginSimple();
            // cut: sitting down at the desk again
            player.SetCollision(false);
            yield return FadeTo(1f, 0.3f);
            player.Teleport(seat, YawTo(seat, lapView), 10f);
            player.EyeOffset = -0.36f; player.SnapEye();
            if (eng != null) { eng.Sit = 1f; eng.Arms = NBEngineer.ArmPose.Desk; }
            yield return FadeTo(0f, 0.3f);
            // roll the chair in to the desk, so the hands really rest on the laptop
            Vector3 atDesk = new Vector3(lapT.position.x + 0.02f, stand.y, lapT.position.z - 0.36f);
            for (float t = 0; t < 0.9f; t += Time.deltaTime) { player.Teleport(Vector3.Lerp(seat, atDesk, Mathf.SmoothStep(0, 1, t / 0.9f))); Look(lapView, 2.5f); yield return null; }
            seat = atDesk;
            // plug the cable in, lean over the keys
            Look(lapView, 2.5f);
            if (eng != null) { eng.Arms = NBEngineer.ArmPose.Reach; eng.ReachTarget = lapT.position + lapT.right * 0.2f; }
            yield return new WaitForSeconds(0.9f);
            Click(lapT.position + lapT.right * 0.2f, 0.8f, 0.9f);
            yield return new WaitForSeconds(0.4f);
            if (eng != null) eng.Arms = NBEngineer.ArmPose.Type;
            yield return Speak("p_comeon", 0.3f);
            { var term = NBLaptopTerm.Ensure(night); player.Zoom = 0.45f; yield return term.Run("unit7.boot", NBStorySimple.Auto); player.Zoom = 0f; }
            night.PlayBeep();
            Subtitle = null;
            // it twitches once, hard, and freezes
            Look(robotFace, 1.6f);
            yield return new WaitForSeconds(0.9f);
            robot.PlayGlitch(0.7f); robot.PlayServo(0.8f);
            yield return HeadTo(Quaternion.Euler(-6, 8, -4), 0.18f, false);   // snaps up, overshoots
            yield return HeadTo(BaseHead, 0.35f, true);
            yield return new WaitForSeconds(1.4f);
            if (eng != null) eng.Arms = NBEngineer.ArmPose.Desk;
            Look(lapView, 1.5f);
            yield return Boot();
            yield return Typed("t1a", Short ? 1.2f : 2.5f);
            if (!Short) { yield return Typed("t1b", 1.2f); yield return Typed("t1c", 1.6f); }
            // stand up
            Vector3 up = new Vector3(-0.6f, stand.y, 1.55f);
            for (float t = 0; t < 1.1f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 1.1f);
                if (eng != null) eng.Sit = 1f - k;
                player.EyeOffset = Mathf.Lerp(-0.36f, 0f, k);
                player.Teleport(Vector3.Lerp(seat, up, k));
                yield return null;
            }
            player.EyeOffset = 0f; player.SetCollision(true);
            if (eng != null) eng.Arms = NBEngineer.ArmPose.Auto;
            EndSimple();
            uneaseOn = true;
            // the first wrongness, before the first minute is out: look away, and when you look back its head is turned to you
            if (Short) yield return WrongHead();

            // ---- 2: the eye ----
            NBStorySimple.Beat = "2_eye";
            objective = NBLoc.T("obj_2");
            MakeLensBox(out var lens);
            yield return Fetch("obj_lens", () => lens.transform.position, "act_lens", lens);
            NBRealAudio.PlayIx("nb_ix_item_generic_pickup", player.cam.transform.position + player.cam.transform.forward * 0.4f, 0.7f);
            objective = NBLoc.T("obj_2");
            yield return WaitUse(() => EyePos, 1.6f, "act_eye", 0.8f);
            NBRealAudio.PlayIx("nb_ix_robot_eye_mount", EyePos, 1f);
            objective = "";   // done: no stale "install the eye" while it wakes up and types
            uneaseOn = false;
            BeginSimple();
            Vector3 fwd = Vector3.ProjectOnPlane(robot.transform.forward, Vector3.up).normalized;
            // cut to a close-up of the empty socket; no hands, just the work's sound
            Vector3 eyeSide = Vector3.Cross(Vector3.up, fwd).normalized;
            if (FPAssembly) { yield return FPEyeInstall(); goto eyeIn; }   // real hands: the lens travels in, two clicks, it wakes (Scripts/FP)
            player.SetCollision(false);
            // lean in to its face, at its eye level (no cut)
            yield return SmoothCam(EyePos + fwd * 0.5f + eyeSide * 0.12f + Vector3.up * 0.02f, EyePos, 1.1f);
            yield return new WaitForSeconds(0.4f);
            // three short twists to seat the lens: push, turn, click
            for (int i = 0; i < 3; i++)
            {
                for (float t = 0; t < 0.35f; t += Time.deltaTime)
                {
                    float a = Mathf.SmoothStep(-0.5f, 0.5f, t / 0.35f);
                    if (eng != null) eng.ReachTarget = EyePos + (robot.transform.right * Mathf.Sin(a) + Vector3.up * (1f - Mathf.Cos(a))) * 0.015f;
                    player.Roll = a * 2f;
                    yield return null;
                }
                Click(EyePos, 0.5f, 1.8f + i * 0.1f);
                yield return new WaitForSeconds(0.18f);
            }
            player.Roll = 0f;
            // the eye: grows in with a small overshoot, whirs, focuses
            var es = new NBSpring1(); es.Set(3.2f, 0.35f, 0f); es.Reset(0f);
            var whir = new GameObject("Whir").AddComponent<AudioSource>(); whir.transform.position = EyePos;
            whir.clip = NBAudio.Servo(); whir.pitch = 2.2f; whir.volume = 0.35f; whir.spatialBlend = 1f; whir.Play(); Destroy(whir.gameObject, 2f);
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { SetEyes(es.Step(1f, Time.deltaTime)); yield return null; }
            SetEyes(1f);
            for (int i = 0; i < 3; i++) { SetEyes(0.92f); yield return new WaitForSeconds(0.07f); SetEyes(1f); yield return new WaitForSeconds(0.16f); }   // focusing
            yield return new WaitForSeconds(0.4f);
            eyeIn:
            // cut back to him standing in front of it; the head follows from now on
            // straighten up and step back, still looking at it: eye level, not over the top of it
            Vector3 standEye = robot.transform.position + fwd * 1.0f; standEye.y = player.transform.position.y;
            yield return SmoothCam(standEye + Vector3.up * 1.5f, EyePos, 1.0f);
            player.SetCollision(true);
            StartFollow();
            Look(EyePos, 4f);
            yield return FadeTo(0f, 0.3f);
            player.Zoom = 0f;
            yield return new WaitForSeconds(0.6f);
            // step back; the head follows
            Vector3 back = player.transform.position + fwd * 0.45f + Vector3.Cross(Vector3.up, fwd) * 0.25f;
            yield return WalkTo(back, 1.2f, () => EyePos);
            yield return Speak("p_sees", 0.3f);
            EndSimple();
            yield return Typed("t2a", 1.4f);
            if (!Short) yield return Typed("t2b", 1.8f);
            // it watches you walk around; then the laptop wants you
            yield return new WaitForSeconds(Short ? 2f : NBStorySimple.Auto ? 4f : 10f);
            yield return EyeFeed(lapView);
            uneaseOn = true;

            // ---- 3: the arm ----
            NBStorySimple.Beat = "3_arm";
            objective = NBLoc.T("obj_3");
            if (spare != null)
            {
                spare.Shoulder.SetPositionAndRotation(FoldTop, Quaternion.Euler(0f, 70f, 90f));
                spare.Show();
                PushOut(spare.Shoulder.gameObject); SnapDown(spare.Shoulder.gameObject);
                yield return Fetch("obj_arm", () => spare.Mid, "act_arm", null, 1.8f);
                StartCarryArm(spare);   // carried in both hands to the robot (Scripts/FP)
                NBRealAudio.PlayIx("nb_ix_robot_arm_pickup", spare.Mid, 1f);
                objective = NBLoc.T("obj_3");
                yield return WaitUse(() => robotArm.position, 1.8f, "act_fit", 0.8f);
                NBRealAudio.PlayIx("nb_ix_robot_arm_mount", robotArm.position, 1f); objective = "";
                uneaseOn = false;
                BeginSimple();
                headFollow = true;
                if (FPAssembly && FPArmHands) { yield return StopCarryArm(false); yield return FPArmAttach(spare, robotArm); }   // real hands: carried, seated, bolted (Scripts/FP)
                else if (Short) yield return ArmOneCut(spare, robotArm); else yield return ArmCuts(spare, robotArm);
                player.Zoom = 0f;
            }
            else BeginSimple();
            if (Short)
            {
                EndSimple(); armOn = true;
                yield return Typed("t3", 1.2f);
                objective = null; uneaseOn = true;
                goto voice;
            }
            // it taps its new fingers on its knee
            Vector3 knee = body.kneeL != null ? body.kneeL.position : robot.transform.position + Vector3.up * 0.5f;
            Look(knee + Vector3.up * 0.1f, 1.4f);
            var taps = new GameObject("Taps").AddComponent<AudioSource>(); taps.transform.position = knee; taps.spatialBlend = 1f;
            taps.clip = NBAudio.FingerTaps(); taps.volume = 0.6f; taps.loop = true; taps.Play();
            for (float t = 0; t < 3.2f; t += Time.deltaTime)
            {
                for (int i = 0; i < body.fingers.Count; i += 2)
                {
                    float tap = Mathf.Max(0f, Mathf.Sin(t * 10f - i * 0.9f)) * 26f;
                    body.fingers[i].localRotation = Quaternion.Euler(-(body.FingerCurl + tap), 0, 0);
                }
                yield return null;
            }
            Destroy(taps.gameObject);
            // then it rolls a nut across the desk, back to him
            Vector3 deskY = new Vector3(0, 0.775f, 0);
            Vector3 n0 = new Vector3(0.0f, 0.79f, 2.3f), n1 = new Vector3(-0.55f, 0.79f, 2.2f);
            var nut = Prop("Nut", PrimitiveType.Cylinder, n0, new Vector3(0.022f, 0.006f, 0.022f), new Color(0.55f, 0.55f, 0.57f), 0.7f, 0.9f);
            SnapDown(nut); n0.y = n1.y = nut.transform.position.y;
            nut.transform.rotation = Quaternion.Euler(0, 0, 90);
            Look(n0, 2f);
            robot.PlayServo(0.3f);
            yield return new WaitForSeconds(0.6f);
            float nextTick = 0f;
            for (float t = 0; t < 2.4f; t += Time.deltaTime)
            {
                float k = 1f - (1f - t / 2.4f) * (1f - t / 2.4f);   // pushed, then slows
                nut.transform.position = Vector3.Lerp(n0, n1, k);
                nut.transform.rotation = Quaternion.LookRotation(n1 - n0) * Quaternion.Euler(0, 90, 0) * Quaternion.Euler(k * 900f, 0, 90);
                if (t > nextTick) { Click(nut.transform.position, 0.12f, 2.4f); nextTick = t + Mathf.Lerp(0.06f, 0.3f, k); }
                Look(nut.transform.position, 4f);
                yield return null;
            }
            yield return new WaitForSeconds(0.6f);
            // he smirks: a little nod
            Look(n1 + Vector3.up * 0.15f, 2f);
            yield return new WaitForSeconds(0.4f);
            Subtitle = NBLoc.T("p_notbad");
            Look(EyePos, 1.4f);
            yield return new WaitForSeconds(2.2f);
            Subtitle = null;
            EndSimple();
            armOn = true;
            yield return Typed("t3", 1.8f);
            yield return ArmTest(lapView);
            yield return TapRhythm(lapT.position + new Vector3(0.45f, 0f, 0.05f));
            objective = null;
            uneaseOn = true;

            // ---- 4: the voice ----
            voice:
            NBStorySimple.Beat = "4_voice";
            if (Short)
            {
                // the voice loads by itself: the laptop starts the upload on its own, you never asked it to
                uneaseOn = false; BeginSimple();
                night.PlayBeep();
                fwd = Vector3.ProjectOnPlane(robot.transform.forward, Vector3.up).normalized;
                yield return VoiceUpload(lapT);
                goto spoke;
            }
            objective = NBLoc.T("obj_4");
            var spk = Prop("SpeakerModule", PrimitiveType.Cube, BenchTop + new Vector3(-0.35f, 0.04f, 0.08f), new Vector3(0.09f, 0.08f, 0.09f), new Color(0.07f, 0.07f, 0.08f), 0.3f);
            var cone = Prop("Cone", PrimitiveType.Cylinder, spk.transform.position + new Vector3(0, 0, -0.046f), new Vector3(0.06f, 0.003f, 0.06f), new Color(0.15f, 0.15f, 0.16f), 0.2f, 0.4f);
            cone.transform.rotation = Quaternion.Euler(90, 0, 0); cone.transform.SetParent(spk.transform, true);
            SnapDown(spk);
            yield return Fetch("obj_speaker", () => spk.transform.position, "act_speaker", spk);
            NBRealAudio.PlayIx("nb_ix_robot_arm_pickup", spk.transform.position, 0.7f);
            objective = NBLoc.T("obj_4");
            Vector3 chest = body.torso != null ? body.torso.position + Vector3.up * 0.12f + fwd * 0.1f : robot.HeadPos - Vector3.up * 0.4f;
            yield return WaitUse(() => chest, 1.5f, "act_install", 0.8f);
            NBRealAudio.PlayIx("nb_ix_connector_plug", chest, 1f); objective = "";
            uneaseOn = false;
            BeginSimple();
            // cut: a close-up of its chest; the speaker goes in with two clicks and a glitch
            player.SetCollision(false);
            yield return FadeTo(1f, 0.25f);
            if (body.torso != null)
            {
                spk.transform.SetParent(body.torso, true);
                spk.transform.position = chest + fwd * 0.03f; spk.transform.rotation = Quaternion.LookRotation(-fwd, Vector3.up);
                spk.transform.localScale = spk.transform.localScale * 0.85f;
            }
            Vector3 cs = Vector3.Cross(Vector3.up, fwd).normalized;
            yield return FadeTo(0f, 0.25f);
            yield return SmoothCam(chest + fwd * 0.6f - cs * 0.15f + Vector3.up * 0.12f, chest, 1.0f);
            yield return new WaitForSeconds(0.6f);
            spk.SetActive(true);
            Click(chest, 0.9f, 1.0f);
            yield return new WaitForSeconds(0.35f);
            Click(chest, 0.7f, 1.3f); robot.PlayGlitch(0.15f);
            yield return new WaitForSeconds(0.7f);
            Vector3 st4 = robot.transform.position + fwd * 1.05f; st4.y = player.transform.position.y;
            yield return SmoothCam(st4 + Vector3.up * 1.5f, EyePos, 1.0f);
            player.SetCollision(true);
            Look(EyePos, 4f);
            yield return VoiceUpload(lapT);
            spoke:
            // three seconds of nothing. then his own voice comes out of it
            NBTension.DeadAir(4f);
            yield return new WaitForSeconds(Short ? 1.6f : 3f);
            var rv = night.RobotVoice;
            var me = Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/player/p_comeon");
            if (rv != null && me != null) { rv.PlayRaw(me, 0.97f); yield return new WaitForSeconds(me.length + 0.5f); }
            var laugh = Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/player/p_laugh");
            if (rv != null && laugh != null) { rv.PlayRaw(laugh, 0.95f); yield return new WaitForSeconds(Mathf.Min(laugh.length, 2.5f) + 0.5f); }
            player.Shake(0.15f);
            yield return Speak("p_myvoice", 0.4f);
            EndSimple();
            yield return Typed("t4", 1.6f);
            if (NBStorySimple.IntroOnly) { yield return new WaitForSeconds(2.5f); yield return IntroToHunt(); yield break; }
            yield return new WaitForSeconds(7f);   // nothing. room tone.

            // ---- 5: it moves when you don't look ----
            NBStorySimple.Beat = "5_unseen";
            yield return Typed("t5q", 0.6f);
            choice = new[] { NBLoc.T("t5a"), NBLoc.T("t5b") };
            int pick = 0;
            for (float t = 0; NBStorySimple.Auto && pick == 0; t += Time.deltaTime) { if (t > 2.2f) pick = NBStorySimple.AutoLate ? 1 : 2; yield return null; }
            while (pick == 0) { if (NBInput.Pressed(NBKey.One)) pick = 1; else if (NBInput.Pressed(NBKey.Two)) pick = 2; yield return null; }
            choice = null;
            NBStorySimple.Promised = pick == 2;
            yield return Typed(pick == 1 ? "t5ra" : "t5rb", 1.6f);
            objective = NBLoc.T("obj_5");
            headFollow = false; uneaseOn = false;
            yield return WatchUntilFour();

            // ---- 6: the lights die at four; the chair is empty ----
            clock = null;
            NBStorySimple.Beat = "6_blackout";
            for (int i = 0; i < 3; i++) { night.ForceBlackout(Random.Range(0.08f, 0.2f)); yield return new WaitForSeconds(Random.Range(0.3f, 0.7f)); }
            night.CineLamp = 0f; night.PlayPowerDown();
            robot.SnapTo(2);                    // gone from the chair
            robot.Body.ApplyPose(NBPose.Stand, 1f);
            yield return new WaitForSeconds(1.2f);
            var fl = NBFlashlight.Instance;
            if (fl != null) { NBFlashlight.Jammed = false; fl.drainPerSecond = 0.002f; fl.AddBattery(1f); fl.ForceOn(); }
            yield return new WaitForSeconds(0.6f);
            StartCoroutine(FreeSay("p_where"));
            yield return Typed("t6a", 1.0f);
            objective = NBLoc.T("obj_6");
            night.CineLamp = 0f;

            // ---- 7: reach the breaker; it only moves when the light is off it ----
            NBStorySimple.Beat = "7_breaker";
            var breaker = MakeBreaker();
            yield return new WaitForSeconds(3f);
            objective = NBLoc.T("obj_7");
            float unlit = 0f; bool saidBehind = false; float hold = 0f;
            float autoT = 0f; Vector3 autoFrom = player.transform.position;
            Vector3 autoTo = breaker.position + breaker.forward * 0.75f; autoTo.y = autoFrom.y;
            if (NBStorySimple.Auto) { player.InputLocked = true; player.SetCollision(false); }
            while (true)
            {
                bool autoHold = false;
                if (NBStorySimple.Auto)
                {
                    autoT += Time.deltaTime;
                    if (NBStorySimple.AutoLate)
                    {
                        // frozen, staring at the breaker; it closes in from the dark
                        Look(breaker.position, 2f);
                    }
                    else
                    {
                        float cyc = Mathf.Repeat(autoT, 4.5f);
                        bool walking = cyc < 2.6f;
                        Vector3 pm = player.transform.position;
                        if (walking)
                        {
                            Vector3 nx = Vector3.MoveTowards(pm, autoTo, Time.deltaTime * 0.75f);
                            if ((nx - pm).sqrMagnitude > 1e-6f) { player.Teleport(nx); if (Mathf.Repeat(autoT, 0.55f) < Time.deltaTime) player.ScriptStep(); }
                            Look(breaker.position, 2.5f);
                        }
                        else Look(robot.HeadPos, 3.2f);   // sweep the torch back onto it
                        autoHold = Vector3.Distance(new Vector3(pm.x, 0, pm.z), new Vector3(autoTo.x, 0, autoTo.z)) < 0.1f;
                        if (autoHold) Look(breaker.position, 4f);
                    }
                }
                night.CineLamp = 0f;
                Vector3 c = player.cam.transform.position;
                Vector3 toR = robot.HeadPos - c; float dR = toR.magnitude;
                bool lit = fl != null && fl.On && dR < 9f && Vector3.Angle(player.cam.transform.forward, toR) < 24f;
                unlit = lit ? 0f : unlit + Time.deltaTime;
                Vector3 pf = player.transform.position; pf.y = 0f;
                Vector3 rf = robot.transform.position; rf.y = 0f;
                float flat = Vector3.Distance(pf, rf);
                if (!saidBehind && Vector3.Distance(pf, new Vector3(breaker.position.x, 0, breaker.position.z)) < 2.6f)
                {
                    saidBehind = true; NBRobotTyper.Type(NBLoc.T("t6b"));
                    Vector3 behind = pf - Vector3.ProjectOnPlane(player.cam.transform.forward, Vector3.up).normalized * 1.7f;
                    PlaceRobot(NBRoom.Clamp(behind), pf);
                    unlit = 0f;
                }
                if (unlit > 1.5f)
                {
                    unlit = 0f;
                    Vector3 step = Vector3.MoveTowards(rf, pf, Mathf.Min(NBStorySimple.Auto && !NBStorySimple.AutoLate ? 0.45f : 0.8f, flat - 0.6f));
                    PlaceRobot(step, pf);
                    if (NBStingers.Instance != null) NBStingers.At(NBStingers.Instance.metalStep, step + Vector3.up * 0.1f, 0.5f, 8f, 0.8f);
                    flat = Vector3.Distance(pf, new Vector3(step.x, 0, step.z));
                }
                if (flat < 0.9f) { yield return EndingTooLate(); yield break; }
                // the breaker: hold E
                Vector3 db = breaker.position - c;
                bool atB = db.magnitude < 1.4f && Vector3.Dot(player.cam.transform.forward, db.normalized) > 0.8f;
                prompt = atB ? NBLoc.T("act_breaker") : null;
                if (atB && (NBInput.Held(NBKey.E) || autoHold)) hold += Time.deltaTime; else hold = Mathf.Max(0f, hold - Time.deltaTime * 2f);
                if (hold > 1.4f) { prompt = null; yield return EndingSwitchedOff(breaker); yield break; }
                yield return null;
            }
        }

        /// He spins round (yaw +180 over `seconds`); returns with the camera facing back the way he came.
        IEnumerator WhipTurn(float seconds, float pitchTo)
        {
            player.ClearFocus();
            float y0 = player.Yaw, p0 = player.Pitch;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / seconds);
                player.Teleport(player.transform.position, y0 + 180f * k, Mathf.Lerp(p0, pitchTo, k));
                yield return null;
            }
            player.Teleport(player.transform.position, y0 + 180f, pitchTo);
        }

        /// Put UNIT-7 so its eyes are `dist` in front of the camera, facing it.
        void FaceToFace(float dist, float drop)
        {
            Vector3 c = player.cam.transform.position;
            Vector3 f = Vector3.ProjectOnPlane(player.cam.transform.forward, Vector3.up).normalized;
            PlaceRobot(player.transform.position + f * dist, player.transform.position);
            robot.Body.neck.localRotation = Quaternion.identity;
            Vector3 want = c + f * dist - Vector3.up * drop;
            robot.transform.position += new Vector3(0, want.y - EyePos.y, 0) + Vector3.ProjectOnPlane(want - EyePos, Vector3.up);
        }

        /// Put the camera's eye at `eye`, looking at `at` (feet stay on the floor; EyeOffset makes up the height).
        /// Eases the first-person camera to a new eye point and aim (no cut, no pop): position, height and look together.
        IEnumerator SmoothCam(Vector3 eye, Vector3 at, float seconds)
        {
            player.ClearFocus();
            Vector3 f0 = player.transform.position; float e0 = player.EyeOffset, y0 = player.Yaw, p0 = player.Pitch;
            Vector3 f1 = new Vector3(eye.x, f0.y, eye.z); float e1 = eye.y - (f1.y + 1.62f);
            Vector3 d = at - eye;
            float y1 = y0 + Mathf.DeltaAngle(y0, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg), p1 = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / seconds);
                player.EyeOffset = Mathf.Lerp(e0, e1, k);
                player.Teleport(Vector3.Lerp(f0, f1, k), Mathf.Lerp(y0, y1, k), Mathf.Lerp(p0, p1, k));
                yield return null;
            }
            player.EyeOffset = e1; player.Teleport(f1, y1, p1);
        }

        void CamAt(Vector3 eye, Vector3 at)
        {
            player.ClearFocus();
            Vector3 feet = new Vector3(eye.x, player.transform.position.y, eye.z);
            player.EyeOffset = eye.y - (feet.y + 1.62f);
            Vector3 d = at - eye;
            player.Teleport(feet, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
            player.SnapEye();
        }

        IEnumerator FadeTo(float a, float seconds)
        {
            if (Card == null) { Card = " "; CardAlpha = 0f; }
            float a0 = CardAlpha;
            for (float t = 0; t < seconds; t += Time.deltaTime) { CardAlpha = Mathf.Lerp(a0, a, t / seconds); yield return null; }
            CardAlpha = a;
            if (a <= 0f) Card = null;
        }

        /// The arm goes on like in the film: no hands on screen, a few cuts with the sound of the work.
        IEnumerator ArmCuts(NBLooseArm spare, Transform robotArm)
        {
            var st = NBStingers.Instance;
            player.SetCollision(false);
            Vector3 sh = robotArm.position;
            Vector3 toCam = Vector3.ProjectOnPlane(player.transform.position - sh, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, toCam).normalized;
            // he lifts it off the bench: the weight, a clank
            if (st != null) st.Ui(st.clank, 0.5f);
            yield return FadeTo(1f, 0.35f); yield return StopCarryArm(true);   // the carried arm and hands go under the black
            spare.Hide();
            yield return new WaitForSeconds(0.4f);
            // cut 1: the arm held up to the empty shoulder, not seated yet
            spare.Shoulder.SetPositionAndRotation(sh + toCam * 0.05f - Vector3.up * 0.035f, Quaternion.AngleAxis(12f, side) * robotArm.rotation);
            spare.Show();
            CamAt(sh + toCam * 0.62f + side * 0.28f + Vector3.up * 0.05f, sh - Vector3.up * 0.08f);
            robot.PlayServo(0.25f);
            yield return FadeTo(0f, 0.3f);
            for (float t = 0; t < 1.4f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 1.4f);
                spare.Shoulder.SetPositionAndRotation(sh + toCam * Mathf.Lerp(0.05f, 0.012f, k) - Vector3.up * Mathf.Lerp(0.035f, 0.005f, k), Quaternion.Slerp(Quaternion.AngleAxis(12f, side) * robotArm.rotation, robotArm.rotation, k));
                yield return null;
            }
            Click(sh, 0.8f, 0.75f);
            yield return FadeTo(1f, 0.2f);
            // cut 2: closer, from the other side; the bolt goes in, ratchet clicks
            spare.Shoulder.SetPositionAndRotation(sh, robotArm.rotation);
            CamAt(sh + toCam * 0.42f - side * 0.22f + Vector3.up * 0.12f, sh);
            yield return FadeTo(0f, 0.2f);
            for (int i = 0; i < 7; i++)
            {
                for (int c = 0; c < 3; c++) { Click(sh, 0.45f + Random.Range(-0.05f, 0.05f), 1.85f + Random.Range(-0.12f, 0.12f)); yield return new WaitForSeconds(0.06f); }
                yield return new WaitForSeconds(Random.Range(0.18f, 0.28f));
            }
            yield return FadeTo(1f, 0.2f);
            // cut 3: the wire connector at its chest
            Vector3 socket = robot.Body.torso != null ? robot.Body.torso.position + Vector3.up * 0.12f + toCam * 0.08f : sh - Vector3.up * 0.15f;
            CamAt(socket + toCam * 0.5f + side * 0.1f + Vector3.up * 0.18f, socket);
            yield return FadeTo(0f, 0.2f);
            yield return new WaitForSeconds(0.5f);
            Click(socket, 0.8f, 1.1f); robot.PlayGlitch(0.12f);
            yield return new WaitForSeconds(0.6f);
            yield return FadeTo(1f, 0.25f);
            // it's on: the robot's own arm
            spare.Hide(); NBLooseArm.ShowRobotArm();
            yield return FadeTo(0f, 0.25f);
            yield return SmoothCam(new Vector3(sh.x, player.transform.position.y + 1.5f, sh.z) + toCam * 1.15f + side * 0.15f, robot.Body.head.position - Vector3.up * 0.15f, 1.0f);
            player.SetCollision(true);
            yield return new WaitForSeconds(0.6f);
        }

        void PlaceRobot(Vector3 feet, Vector3 face)
        {
            feet.y = robot.transform.position.y;
            Vector3 d = face - feet; d.y = 0;
            robot.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(d.sqrMagnitude > 0.001f ? d.normalized : Vector3.forward, Vector3.up));
            robot.Body.ApplyPose(NBPose.Stand, 1f);
            robot.Body.neck.localRotation = Quaternion.Euler(8f, Random.Range(-8f, 8f), Random.Range(-14f, 14f));
        }

        /// What changed while you weren't looking.
        void ApplyStage(int s)
        {
            var b = robot.Body;
            switch (s)
            {
                case 1:   // the head is turned to you, tilted
                    b.neck.localRotation = Quaternion.Euler(4f, -55f, 0f);
                    b.head.localRotation = Quaternion.Euler(b.HeadPitchBase, 0f, 24f);
                    break;
                case 2:   // its new hand rests on the desk
                    if (b.shoulderL != null) b.shoulderL.localRotation = Quaternion.Euler(-80f, 0f, 30f);
                    if (b.elbowL != null) b.elbowL.localRotation = Quaternion.Euler(-25f, 0f, 0f);
                    break;
                case 3:   // a foot off the chair, leaning toward you
                    if (b.kneeR != null) b.kneeR.localRotation = Quaternion.Euler(30f, 0f, 0f);
                    if (b.torso != null) b.torso.localRotation = Quaternion.Euler(14f, 0f, 0f);
                    robot.transform.position += robot.transform.forward * 0.12f;
                    break;
                case 4:   // standing beside the chair, closer
                    Vector3 pf = player.transform.position;
                    PlaceRobot(robot.posePoints.Length > 1 ? robot.posePoints[1].transform.position : robot.transform.position, pf);
                    b.neck.localRotation = Quaternion.Euler(10f, 0f, 18f);
                    break;
            }
        }

        Transform MakeBreaker()
        {
            var root = new GameObject("Breaker").transform;
            root.position = new Vector3(2.45f, 1.3f, -1.2f);
            root.rotation = Quaternion.LookRotation(Vector3.left);
            var box = Prop("Box", PrimitiveType.Cube, root.position, new Vector3(0.08f, 0.32f, 0.22f), new Color(0.2f, 0.21f, 0.22f), 0.35f, 0.5f);
            box.transform.SetParent(root, true);
            var lever = Prop("Lever", PrimitiveType.Cube, root.position + new Vector3(-0.06f, 0.06f, 0f), new Vector3(0.05f, 0.14f, 0.03f), new Color(0.7f, 0.08f, 0.05f), 0.3f);
            lever.transform.SetParent(root, true);
            var led = new GameObject("BreakerLed").AddComponent<Light>();
            led.type = LightType.Point; led.color = new Color(1f, 0.1f, 0.05f); led.intensity = 0.12f; led.range = 0.35f;
            led.transform.position = root.position + new Vector3(-0.1f, 0.18f, 0f); led.transform.SetParent(root, true);
            return root;
        }

        // ---------------- endings ----------------
        /// qo'l.test: a slider on the laptop moves the new arm for real... then it grabs on its own, once.
        IEnumerator ArmTest(Vector3 lapView)
        {
            objective = NBLoc.T("obj_check");
            night.PlayBeep();
            yield return WaitUse(() => lapView, 1.6f, "act_check", 0.8f);
            objective = null;
            BeginSimple();
            var term = NBLaptopTerm.Ensure(night);
            player.FocusOn(night.laptopScreen != null ? night.laptopScreen : night.laptop);
            player.Zoom = 0.45f;
            yield return term.Run("qo'l.test", NBStorySimple.Auto);
            var b = robot.Body;
            Quaternion s0 = b.shoulderL != null ? b.shoulderL.localRotation : Quaternion.identity, e0 = b.elbowL != null ? b.elbowL.localRotation : Quaternion.identity;
            float v = 0f;
            yield return term.Out("chap qo'l: servo 1-4 ... OK");
            yield return term.Out("[A]/[D] yoki strelkalar — qo'lni yurgizish");
            player.Zoom = 0f; player.ClearFocus();
            Vector3 armAt = b.shoulderL != null ? b.shoulderL.position : EyePos;
            for (float t = 0; t < 6f; t += Time.deltaTime)
            {
                float input = 0f;
                if (NBStorySimple.Auto) v = 0.5f - 0.5f * Mathf.Cos(t * 1.6f);
                else
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    if (kb != null) { if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input += 1f; if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input -= 1f; }
                    v = Mathf.Clamp01(v + input * Time.deltaTime * 0.6f);
                }
                int n = Mathf.RoundToInt(v * 12f);
                term.Overlay = "CHAP QO'L  [" + new string('#', n) + new string('-', 12 - n) + "]  " + Mathf.RoundToInt(v * 90f) + "°";
                if (b.shoulderL != null) b.shoulderL.localRotation = s0 * Quaternion.Euler(-v * 75f, 0, 0);
                if (b.elbowL != null) b.elbowL.localRotation = e0 * Quaternion.Euler(-v * 40f, 0, 0);
                if (Mathf.Abs(input) > 0f || NBStorySimple.Auto) { if (Random.value < 0.08f) robot.PlayServo(0.05f); }
                Look(Vector3.Lerp(lapView, armAt, Mathf.Clamp01(t / 1.2f) * 0.7f), 2.5f);
                yield return null;
            }
            // it takes over: the slider runs on its own, the hand closes hard
            term.Overlay = "<color=#ff5a4a>BOSHQARUV: UNIT-7</color>";
            robot.PlayServo(0.6f);
            Look(armAt, 4f);
            for (float t = 0; t < 0.5f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.5f);
                if (b.shoulderL != null) b.shoulderL.localRotation = s0 * Quaternion.Euler(-Mathf.Lerp(v * 75f, 95f, k), 0, 0);
                for (int i = 0; i < b.fingers.Count; i++) b.fingers[i].localRotation = Quaternion.Euler(-Mathf.Lerp(b.FingerCurl, 95f, k), 0, 0);
                yield return null;
            }
            Click(armAt, 0.9f, 0.7f);
            yield return new WaitForSeconds(1.4f);
            for (float t = 0; t < 0.9f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.9f);
                if (b.shoulderL != null) b.shoulderL.localRotation = Quaternion.Slerp(s0 * Quaternion.Euler(-95f, 0, 0), s0, k);
                if (b.elbowL != null) b.elbowL.localRotation = Quaternion.Slerp(b.elbowL.localRotation, e0, k);
                for (int i = 0; i < b.fingers.Count; i++) b.fingers[i].localRotation = Quaternion.Euler(-Mathf.Lerp(95f, b.FingerCurl, k), 0, 0);
                yield return null;
            }
            term.Overlay = null;
            yield return term.Out("qo'l.test: tugadi", "#7fd88f");
            EndSimple();
        }

        /// ovoz.yuklash: a waveform crawls on the screen, then the voice module wakes.
        /// Short intro by default (review: 7-9 min of chores before anything happens); -nbLongIntro brings the old one back.
        public static bool Short = !System.Environment.CommandLine.Contains("-nbLongIntro");

        /// 20 s cold open: the dark NII corridor, UNIT-7 standing at the far end under one lamp; the lights stutter and
        /// each time they come back it is closer. Cut to black: "3 SOAT OLDIN".
        static bool BodyRenderer(Renderer r, Transform playerT) =>
            r.transform.IsChildOf(playerT) || r.GetComponentInParent<NBEngineer>() != null || r.name.StartsWith("Engineer") || r.name == "armsmesh" ||
            r.transform.root.name == "Engineer" || (r.sharedMaterial != null && (r.sharedMaterial.name.StartsWith("NB_FPArms") || r.sharedMaterial.name.StartsWith("NB_Eng_")));
        IEnumerator KeepBodyHidden(System.Collections.Generic.List<Renderer> hidden)
        {
            int extra = 0;
            while (NBStorySimple.Beat == "0_coldopen")
            {
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    if (!r.forceRenderingOff && BodyRenderer(r, player.transform)) { r.forceRenderingOff = true; hidden.Add(r); extra++; }
                yield return new WaitForSeconds(0.25f);
            }
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            Debug.Log($"NBCOLDOPEN body shown again (caught {extra} late renderers)");
        }

        IEnumerator ColdOpen(Vector3 seat, Vector3 filmView)
        {
            // Sound-led 17 s hook. Black and a dying tube; a dressed corridor lit by ONE flickering tube; every time the
            // tube dies and comes back UNIT-7 is closer, in a new still pose, never seen moving; then one lunge and black.
            NBStorySimple.Beat = "0_coldopen";
            Vector3 rp = robot.transform.position; Quaternion rr = robot.transform.rotation;
            Vector3 eye = new Vector3(13.6f, 1.6f, -1.85f);
            float floorY = Physics.Raycast(new Vector3(20f, 1f, -1.95f), Vector3.down, out var fh, 3f, ~0, QueryTriggerInteraction.Ignore) ? fh.point.y : 0f;
            Vector3 far = new Vector3(25.5f, floorY, -2.0f), mid = new Vector3(19.2f, floorY, -1.65f), near = new Vector3(15.75f, floorY, -1.95f);
            player.SetCollision(false);
            Card = " "; CardAlpha = 1f;
            robot.transform.position = new Vector3(0f, -50f, 0f);   // not there yet
            SetEyes(0f);
            // only our tube lights this stretch: the corridor's own lamps go dark for the shot and come back after
            // the camera floats free for this shot: the player's own body and FP arms must not be in front of it
            var hiddenBody = new System.Collections.Generic.List<Renderer>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (!r.forceRenderingOff && (r.transform.IsChildOf(player.transform) || r.GetComponentInParent<NBEngineer>() != null || r.name.StartsWith("Engineer") || r.name == "armsmesh" || (r.sharedMaterial != null && (r.sharedMaterial.name.StartsWith("NB_FPArms") || r.sharedMaterial.name.StartsWith("NB_Eng_")))))
                { r.forceRenderingOff = true; hiddenBody.Add(r); }   // forceRenderingOff: NBEngineer/FP toggle .enabled every frame
            Debug.Log($"NBCOLDOPEN hid {hiddenBody.Count} player-body renderers");
            StartCoroutine(KeepBodyHidden(hiddenBody));   // the engineer model can spawn after this point: keep catching it
            var dimmed = new System.Collections.Generic.List<Light>();
            foreach (var L in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (L.enabled && L.type != LightType.Directional && Mathf.Abs(L.transform.position.z + 1.95f) < 3f && L.transform.position.x > 6f && L.transform.position.x < 34f && L.transform.position.y > -1f)
                { L.enabled = false; dimmed.Add(L); }
            var dress = new GameObject("ColdOpenDressing").transform;
            ColdOpenDress(dress, floorY);
            var tube = new GameObject("ColdOpenTube").AddComponent<Light>(); tube.type = LightType.Point; tube.range = 9f; tube.color = new Color(0.86f, 0.95f, 1f); tube.shadows = LightShadows.Soft;
            tube.transform.position = new Vector3(18.4f, floorY + 2.85f, -1.95f);
            var fill = new GameObject("ColdOpenFill").AddComponent<Light>(); fill.type = LightType.Point; fill.range = 16f; fill.intensity = 0.25f; fill.color = new Color(0.45f, 0.58f, 0.8f); fill.shadows = LightShadows.None;
            fill.transform.position = new Vector3(20f, floorY + 2.2f, -1.95f);
            var buzz = NBSoundtrack.Play3D(NBSoundtrack.Clip("Ambience/nb_src_fluorescent_tube"), tube.transform.position, 0.5f, 1f, 14f, 1f);
            if (buzz != null) buzz.loop = true;
            float tubeOn = 1f;
            System.Action<float> Tube = v => { tubeOn = v; tube.intensity = 2.4f * v; if (buzz != null) buzz.volume = 0.5f * v; };
            Tube(0f);
            Vector3 Drift(float t) => eye + new Vector3(0f, Mathf.Sin(t * 0.9f) * 0.008f + Mathf.Sin(t * 2.3f) * 0.002f, Mathf.Sin(t * 0.55f) * 0.012f);
            Vector3 aim = new Vector3(24f, floorY + 1.35f, -1.95f);
            // 0-3 s: black. a far servo tick at 1.8 s
            for (float t = 0; t < 3f; t += Time.deltaTime) { CardAlpha = 1f; CamAt(Drift(t), aim); if (t > 1.8f && t - Time.deltaTime <= 1.8f) NBSoundtrack.Play3D(NBSoundtrack.Pick("Robot/nb_robot_servo_short_", 4), far, 0.25f, 0.9f, 30f, 2f); yield return null; }
            // 3-7 s: the tube stutters on; the camera drifts like someone who just stopped walking
            float[] stutter = { 3.0f, 3.12f, 3.25f, 3.5f, 3.6f };
            int si = 0;
            for (float t = 3f; t < 7f; t += Time.deltaTime)
            {
                CardAlpha = Mathf.Clamp01(1f - (t - 3f) / 0.8f); if (CardAlpha <= 0f) Card = null;
                while (si < stutter.Length && t >= stutter[si]) { si++; Tube(si % 2 == 1 ? 1f : 0.15f); if (si == 1) NBSoundtrack.Play3D(NBSoundtrack.Pick("Ambience/nb_os_lamp_flicker_", 3), tube.transform.position, 0.5f, 1f, 14f, 1f); }
                if (si >= stutter.Length) Tube(0.9f + Mathf.PerlinNoise(t * 7f, 0f) * 0.12f);
                CamAt(Drift(t), aim);
                yield return null;
            }
            // three outages. each comes back to a new still pose, closer; the silences get longer
            var stages = new[] { (at: 7.0f, off: 0.3f, pos: far, pose: NBPose.Stand, tilt: 0f), (at: 10.2f, off: 0.45f, pos: mid, pose: NBPose.Lean, tilt: 22f), (at: 13.6f, off: 0.6f, pos: near, pose: NBPose.Stand, tilt: -14f) };
            float tt = 7f;
            foreach (var st in stages)
            {
                for (; tt < st.at; tt += Time.deltaTime) { Tube(0.92f + Mathf.PerlinNoise(tt * 6f, 1f) * 0.1f); CamAt(Drift(tt), aim); yield return null; }
                Tube(0f); NBSoundtrack.Play3D(NBSoundtrack.Clip("Ambience/nb_os_lamp_pop"), tube.transform.position, 0.45f, 1f, 14f, 1f);
                PlaceRobot(st.pos, eye);
                robot.Body.ApplyPose(st.pose, 1f);
                robot.Body.neck.localRotation = Quaternion.Euler(6f, 0f, st.tilt);
                SetEyes(1f);
                for (float o = 0; o < st.off; o += Time.deltaTime) { tt += Time.deltaTime; CamAt(Drift(tt), aim); yield return null; }
                Tube(1f);
                NBSoundtrack.Play3D(NBSoundtrack.Pick("Robot/nb_robot_servo_short_", 4), robot.HeadPos, 0.4f, 0.95f, 25f, 1f);
                aim = Vector3.Lerp(aim, robot.HeadPos - Vector3.up * 0.05f, 0.6f);
            }
            for (; tt < 15.2f; tt += Time.deltaTime) { CamAt(Drift(tt), Vector3.Lerp(aim, robot.HeadPos, Mathf.Clamp01((tt - 13.6f) / 1.2f))); yield return null; }
            // 15.2 s: the hard dark beat, then the single lunge (1 s), the sting at stream-safe level, cut to black
            Tube(0f); if (buzz != null) buzz.Stop();
            yield return new WaitForSeconds(0.5f);
            Vector3 lungeFrom = robot.transform.position, toEye = new Vector3(eye.x, floorY, eye.z);
            Vector3 lungeTo = toEye + (lungeFrom - toEye).normalized * 1.05f;   // the face stops ~0.9 m from the lens (closer reads as the camera clipping into it)
            Tube(1f); tube.intensity = 3.2f;
            var sting = new GameObject("ColdOpenSting").AddComponent<AudioSource>(); sting.spatialBlend = 0f; sting.priority = 0;
            sting.clip = NBSoundtrack.Clip("Scare/nb_scare_kill"); sting.volume = 0.7f * NBScreamer.StingVolume * NBSoundtrack.SfxVolume; if (sting.clip != null) sting.Play();
            NBScreamer.MarkSting();
            robot.Body.ApplyPose(NBPose.Reach, 1f);
            for (float t = 0; t < 0.45f; t += Time.deltaTime)
            {
                float k = 1f - Mathf.Pow(1f - t / 0.45f, 3f);
                robot.transform.position = Vector3.Lerp(lungeFrom, lungeTo, k);
                CamAt(eye + Random.insideUnitSphere * 0.01f * k, robot.HeadPos);
                yield return null;
            }
            player.Punch(1f);
            yield return new WaitForSeconds(0.25f);
            Card = " "; CardAlpha = 1f;   // hard cut to black
            Destroy(tube.gameObject); Destroy(fill.gameObject); Destroy(dress.gameObject); if (buzz != null) Destroy(buzz.gameObject); Destroy(sting.gameObject, 4f);
            foreach (var L in dimmed) if (L != null) L.enabled = true;
            foreach (var r in hiddenBody) if (r != null) r.forceRenderingOff = false;
            yield return new WaitForSeconds(0.9f);
            Card = "RECURSIVE IMPROVEMENT";
            for (float t = 0; t < 2.2f; t += Time.deltaTime) { CardAlpha = 1f; yield return null; }
            Card = " "; yield return new WaitForSeconds(0.5f);
            Card = "3 SOAT OLDIN";
            for (float t = 0; t < 2.2f; t += Time.deltaTime) { CardAlpha = 1f; yield return null; }
            Card = " ";
            robot.transform.SetPositionAndRotation(rp, rr);
            robot.SnapTo(0);
            robot.Body.neck.localRotation = Quaternion.identity;
            robot.Body.head.localRotation = Quaternion.Euler(48, 0, 10);
            SetEyes(0f);
            player.Teleport(seat, YawTo(seat, filmView), 8f);
            player.EyeOffset = -0.36f; player.SnapEye();
            Debug.Log("NBCINE coldopen done");
        }

        /// Cold-open set dressing (runtime, removed after the shot): floor paper, a fallen chair, cables, a wet patch.
        static void ColdOpenDress(Transform root, float y)
        {
            var rnd = new System.Random(77);
            var paper = NBMat.Lit(new Color(0.62f, 0.6f, 0.52f), 0f, 0.05f);
            var dark = NBMat.Lit(new Color(0.07f, 0.07f, 0.075f), 0.4f, 0.35f);
            var wood = NBMat.Lit(new Color(0.28f, 0.2f, 0.13f), 0f, 0.25f);
            var wet = NBMat.Lit(new Color(0.05f, 0.055f, 0.06f), 0f, 0.92f);
            GameObject B(string n, Vector3 p, Vector3 sc, Material m, Vector3 eul)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(g.GetComponent<Collider>()); g.name = n;
                g.transform.SetParent(root, false); g.transform.position = p; g.transform.localScale = sc; g.transform.rotation = Quaternion.Euler(eul);
                g.GetComponent<Renderer>().sharedMaterial = m; return g;
            }
            for (int i = 0; i < 14; i++)
            {
                float x = 14.5f + (float)rnd.NextDouble() * 12f, z = -3.0f + (float)rnd.NextDouble() * 2.1f;
                B("Paper" + i, new Vector3(x, y + 0.0015f + i * 0.0012f, z), new Vector3(0.21f, 0.001f, 0.297f), paper, new Vector3((float)rnd.NextDouble() * 4f, (float)rnd.NextDouble() * 360f, 0f));
            }
            B("WetPatch", new Vector3(17.2f, y + 0.0008f, -1.7f), new Vector3(1.6f, 0.0005f, 0.9f), wet, new Vector3(0f, 12f, 0f));
            // a fallen chair on its side by the left wall
            var ch = new GameObject("FallenChair").transform; ch.SetParent(root, false); ch.position = new Vector3(16.6f, y + 0.22f, -2.85f); ch.rotation = Quaternion.Euler(0f, 35f, 88f);
            B("Seat", ch.position, new Vector3(0.42f, 0.03f, 0.42f), wood, ch.eulerAngles).transform.SetParent(ch, true);
            foreach (var o in new[] { new Vector3(-0.18f, -0.22f, -0.18f), new Vector3(0.18f, -0.22f, -0.18f), new Vector3(-0.18f, -0.22f, 0.18f), new Vector3(0.18f, -0.22f, 0.18f) })
                B("Leg", ch.TransformPoint(o), new Vector3(0.025f, 0.44f, 0.025f), dark, ch.eulerAngles).transform.SetParent(ch, true);
            B("Back", ch.TransformPoint(new Vector3(0f, 0.25f, 0.2f)), new Vector3(0.42f, 0.5f, 0.03f), wood, ch.eulerAngles).transform.SetParent(ch, true);
            // two cables snaking along the floor
            for (int c = 0; c < 2; c++)
                for (int i = 0; i < 18; i++)
                {
                    float x = 15f + i * 0.55f, z = -2.9f + c * 1.9f + Mathf.Sin(i * 0.8f + c) * 0.12f;
                    B("Cable", new Vector3(x, y + 0.012f, z), new Vector3(0.58f, 0.022f, 0.022f), dark, new Vector3(0f, Mathf.Cos(i * 0.8f + c) * 12f, 0f));
                }
        }

        /// The first wrongness: you look away; when you look back, its head is turned toward you. Nobody touched it.
        IEnumerator WrongHead()
        {
            Vector3 head = robot.HeadPos;
            float w = 0f;
            while (w < 9f && Vector3.Dot(player.cam.transform.forward, (head - player.cam.transform.position).normalized) > 0.45f) { w += Time.deltaTime; yield return null; }
            if (w >= 9f) yield break;   // never looked away: it waits for another time
            Vector3 toYou = player.transform.position - robot.transform.position; toYou.y = 0f;
            float yaw = Vector3.SignedAngle(robot.transform.forward, toYou, Vector3.up);
            robot.Body.neck.localRotation = Quaternion.Euler(4f, Mathf.Clamp(yaw, -55f, 55f), 0f);
            robot.Body.head.localRotation = Quaternion.Euler(robot.Body.HeadPitchBase, 0f, 14f);
            NBSoundtrack.Play3D(NBSoundtrack.Pick("Robot/nb_robot_twitch_", 4), robot.HeadPos, 0.35f, 1f, 8f, 0.5f);
            Debug.Log($"NBCINE wronghead after {w:0.0}s yaw={yaw:0}");
            // hold it until you look back, then a beat
            for (float t = 0; t < 12f && Vector3.Dot(player.cam.transform.forward, (robot.HeadPos - player.cam.transform.position).normalized) < 0.8f; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(1.2f);
        }

        /// The arm in one cut: lift it, black, the bolt's ratchet, and it's on.
        IEnumerator ArmOneCut(NBLooseArm spare, Transform robotArm)
        {
            var st = NBStingers.Instance;
            if (st != null) st.Ui(st.clank, 0.5f);
            yield return FadeTo(1f, 0.3f); yield return StopCarryArm(true);   // the carried arm and hands go under the black
            spare.Hide();
            Vector3 sh = robotArm.position;
            for (int i = 0; i < 5; i++)
            {
                for (int c = 0; c < 3; c++) { Click(sh, 0.45f + Random.Range(-0.05f, 0.05f), 1.85f + Random.Range(-0.12f, 0.12f)); yield return new WaitForSeconds(0.06f); }
                yield return new WaitForSeconds(Random.Range(0.15f, 0.22f));
            }
            NBLooseArm.ShowRobotArm(); robot.PlayGlitch(0.12f);
            Vector3 toCam = Vector3.ProjectOnPlane(player.transform.position - sh, Vector3.up).normalized;
            CamAt(new Vector3(sh.x, player.transform.position.y + 1.5f, sh.z) + toCam * 1.15f, robot.Body.head.position - Vector3.up * 0.15f);
            yield return FadeTo(0f, 0.35f);
            // its new fingers close once, slowly
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { for (int i = 0; i < robot.Body.fingers.Count; i++) robot.Body.fingers[i].localRotation = Quaternion.Euler(-(robot.Body.FingerCurl + Mathf.Sin(t / 1.2f * Mathf.PI) * 40f), 0, 0); yield return null; }
            player.SetCollision(true);
        }

        IEnumerator VoiceUpload(Transform lapT)
        {
            var term = NBLaptopTerm.Ensure(night);
            yield return FadeTo(1f, 0.25f);
            Vector3 lapView = night.laptopScreen != null ? night.laptopScreen.position : lapT.position;
            CamAt(lapT.position + new Vector3(0.02f, 0.42f, -0.48f), lapView);
            yield return FadeTo(0f, 0.25f);
            player.Zoom = 0.4f;
            yield return term.Run("ovoz.yuklash", NBStorySimple.Auto);
            yield return term.Out("ovoz namunasi: operator (mikrofon)  ... ");
            string bars = " ▁▂▃▄▅▆▇█";
            for (float t = 0; t < 3.2f; t += Time.deltaTime)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < 40; i++) sb.Append(bars[Mathf.Clamp((int)((Mathf.PerlinNoise(i * 0.35f, t * 6f) * 1.2f) * 8f), 0, 8)]);
                term.Overlay = sb.ToString() + "  " + Mathf.RoundToInt(Mathf.Clamp01(t / 3f) * 100f) + "%";
                yield return null;
            }
            term.Overlay = null;
            yield return term.Out("ovoz: YUKLANDI", "#7fd88f");
            player.Zoom = 0f;
            Look(EyePos, 2f);
            yield return new WaitForSeconds(0.8f);
        }

        /// The hunt's bridge: it asks if you'll turn it off; you go for the breaker; the lights die before your hand gets there;
        /// you come to on the floor, the lamp stuttering, and its chair is empty.
        IEnumerator IntroToHunt()
        {
            NBStorySimple.Beat = "5_breaker";
            yield return Typed("t5q", 1.4f);
            objective = NBLoc.T("obj_7");
            var breaker = MakeBreaker();
            uneaseOn = false; headFollow = true;
            if (NBStorySimple.Auto)
            {
                Vector3 to = breaker.position + breaker.forward * 0.75f; to.y = player.transform.position.y;
                yield return WalkTo(to, 2.4f, () => breaker.position);
            }
            else
            {
                float hold = 0f;
                while (hold < 0.5f)
                {
                    Vector3 c = player.cam.transform.position, db = breaker.position - c;
                    bool atB = db.magnitude < 1.5f && Vector3.Dot(player.cam.transform.forward, db.normalized) > 0.8f;
                    prompt = atB ? NBLoc.T("act_breaker") : null;
                    if (atB && NBInput.Held(NBKey.E)) hold += Time.deltaTime;
                    yield return null;
                }
                prompt = null;
            }
            objective = null;
            BeginSimple();
            // the hand is on the lever... and everything dies first
            Look(breaker.position, 4f);
            yield return new WaitForSeconds(0.5f);
            for (int i = 0; i < 3; i++) { night.ForceBlackout(Random.Range(0.06f, 0.16f)); yield return new WaitForSeconds(Random.Range(0.15f, 0.35f)); }
            night.CineLamp = 0f; night.PlayPowerDown();
            robot.PlayServo(1f);
            player.Shake(0.5f);
            Card = " "; CardAlpha = 1f;
            NBTension.DeadAir(3f);
            yield return new WaitForSeconds(2.6f);
            // gone from the chair
            robot.transform.position = new Vector3(-2.2f, -5f, -2.5f);
            // on the floor, head on the concrete, the room sideways; slowly up
            Vector3 floorAt = player.transform.position + Vector3.ProjectOnPlane(-breaker.forward, Vector3.up).normalized * 0.4f;
            player.SetCollision(false);
            Vector3 chair = new Vector3(-0.2f, floorAt.y + 0.6f, 2.3f);
            float yawChair = YawTo(floorAt, chair);
            player.Teleport(floorAt, yawChair + 35f, -8f); player.EyeOffset = -1.35f; player.Roll = 70f;
            night.CineLamp = 0.25f;
            for (float t = 0; t < 2.2f; t += Time.deltaTime) { CardAlpha = 1f - t / 2.2f * 0.85f + Mathf.Sin(t * 9f) * 0.05f; yield return null; }
            Card = null; CardAlpha = 0f;
            for (float t = 0; t < 2.6f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 2.6f);
                player.Roll = Mathf.Lerp(70f, 0f, k); player.EyeOffset = Mathf.Lerp(-1.35f, -0.5f, k);
                player.Teleport(floorAt, Mathf.Lerp(yawChair + 35f, yawChair, k), Mathf.Lerp(-8f, 6f, k));
                night.CineLamp = Random.value < 0.1f ? 0f : 0.25f;
                yield return null;
            }
            // the chair: empty
            Look(chair, 2.5f);
            yield return new WaitForSeconds(1.6f);
            yield return Speak("p_where", 0.3f);
            for (float t = 0; t < 1.0f; t += Time.deltaTime) { player.EyeOffset = Mathf.Lerp(-0.5f, 0f, Mathf.SmoothStep(0, 1, t)); yield return null; }
            player.EyeOffset = 0f; player.Roll = 0f; player.SetCollision(true);
            night.CineLamp = -1f;
            NBStorySimple.Beat = "hunt";
            headFollow = false;
            EndSimple();
            prompt = null; objective = null;
        }

        IEnumerator EndingSwitchedOff(Transform breaker)
        {
            BeginSimple();
            objective = null;
            var lever = breaker.Find("Lever");
            if (lever != null) lever.position -= Vector3.up * 0.1f;
            Click(breaker.position, 1f, 0.7f); night.PlayPowerDown();
            if (NBFlashlight.Instance != null) NBFlashlight.Instance.ForceOff();
            var led = breaker.GetComponentInChildren<Light>(); if (led != null) led.enabled = false;
            yield return new WaitForSeconds(1.2f);
            // he turns: it is frozen half a metre away, its hand reaching for him
            Vector3 pf = player.transform.position;
            yield return WhipTurn(1.1f, 4f);
            FaceToFace(0.85f, 0.05f);
            robot.Body.ApplyPose(NBPose.Reach, 1f);
            var torch = new GameObject("Last").AddComponent<Light>();   // the breaker's dying glow on its face
            torch.type = LightType.Point; torch.color = new Color(1f, 0.25f, 0.18f); torch.intensity = 0.5f; torch.range = 2.2f;
            torch.transform.position = player.cam.transform.position + Vector3.up * 0.2f;
            yield return new WaitForSeconds(3.2f);   // silence
            Destroy(torch.gameObject);
            Card = " "; for (float t = 0; t < 1.5f; t += Time.deltaTime) { CardAlpha = t / 1.5f; yield return null; }
            CardAlpha = 1f;
            yield return new WaitForSeconds(1.5f);
            // morning: grey light, he is asleep at the desk; the phone buzzes
            robot.transform.position = new Vector3(-2.2f, -5f, -2.5f);   // gone
            night.AmbientOverride = new Color(0.32f, 0.33f, 0.35f);
            night.CineLamp = 0f;
            var dawn = new GameObject("Dawn").AddComponent<Light>(); dawn.type = LightType.Directional; dawn.color = new Color(0.62f, 0.68f, 0.78f); dawn.intensity = 0.35f; dawn.transform.rotation = Quaternion.Euler(35f, 160f, 0f);
            Vector3 seat = new Vector3(-0.85f, pf.y, 2.05f);
            player.SetCollision(false);
            player.Teleport(seat, 0f, 55f); player.EyeOffset = -0.48f; player.Roll = 9f;
            var eng = NBEngineer.Instance; if (eng != null) { eng.Sit = 1f; eng.Arms = NBEngineer.ArmPose.Desk; }
            Vector3 phonePos = night.laptop.position + new Vector3(0.3f, 0.006f, -0.22f);
            var phone = Prop("Phone", PrimitiveType.Cube, phonePos, new Vector3(0.075f, 0.008f, 0.15f), new Color(0.04f, 0.04f, 0.05f), 0.8f);
            var screen = Prop("Screen", PrimitiveType.Quad, phonePos + Vector3.up * 0.0045f, new Vector3(0.066f, 0.135f, 1f), Color.black, 0.9f);
            screen.transform.rotation = Quaternion.Euler(90, 0, 0);
            var sm = new Material(Shader.Find("Universal Render Pipeline/Unlit")); sm.SetColor("_BaseColor", new Color(0.65f, 0.75f, 0.9f)); screen.GetComponent<Renderer>().material = sm;
            var tg = new GameObject("Text"); tg.transform.SetParent(screen.transform, false); tg.transform.localPosition = new Vector3(0, 0, -0.01f);
            var tm = tg.AddComponent<TextMesh>(); tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); tg.GetComponent<MeshRenderer>().material = tm.font.material;
            tm.text = NBLoc.T("unknown_number") + "\n\n" + NBLoc.T(NBStorySimple.Promised ? "ending_phone_promised" : "ending_phone");
            tm.fontSize = 64; tm.characterSize = 0.0022f / 0.066f; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = Color.black;
            Look(phonePos, 6f);
            for (float t = 0; t < 1.6f; t += Time.deltaTime) { CardAlpha = 1f - t / 1.6f; yield return null; }
            Card = null; CardAlpha = 0f;
            yield return new WaitForSeconds(1.0f);
            for (int i = 0; i < 2; i++)
            {
                if (NBStingers.Instance != null) NBStingers.At(NBStingers.Instance.phoneBuzz, phonePos, 0.8f, 4f, 1f);
                for (float t = 0; t < 0.6f; t += Time.deltaTime) { phone.transform.position = phonePos + new Vector3(Mathf.Sin(t * 90f) * 0.0015f, 0, 0); yield return null; }
                yield return new WaitForSeconds(0.9f);
            }
            // he wakes, lifts his head to it
            for (float t = 0; t < 1.6f; t += Time.deltaTime) { player.Roll = Mathf.Lerp(9f, 0f, t / 1.6f); player.EyeOffset = Mathf.Lerp(-0.48f, -0.36f, t / 1.6f); yield return null; }
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { player.Zoom = Mathf.Lerp(0f, 0.7f, t / 1.2f); yield return null; }
            yield return new WaitForSeconds(3.0f);
            player.Zoom = 0f;
            Card = " "; CardAlpha = 1f;
            night.InCutscene = false;
            night.EndStory(NBLoc.T("end_off_t"), NBLoc.T("tbc"));
        }

        IEnumerator EndingTooLate()
        {
            BeginSimple();
            objective = null; prompt = null;
            // he turns: its face, right up close; the light dies
            yield return WhipTurn(0.35f, 2f);
            FaceToFace(0.42f, 0.02f);
            var glow = new GameObject("FaceGlow").AddComponent<Light>();
            glow.type = LightType.Point; glow.color = new Color(0.85f, 0.9f, 1f); glow.intensity = 0.8f; glow.range = 1.5f;
            glow.transform.position = player.cam.transform.position + Vector3.down * 0.15f;
            robot.PlayGlitch(0.9f);
            night.Spike(1f); player.Shake(0.6f);
            if (robot.screamClip != null && robot.Voice != null) robot.Voice.PlayOneShot(robot.screamClip, 0.8f);
            yield return new WaitForSeconds(1.3f);
            Destroy(glow.gameObject);
            if (NBFlashlight.Instance != null) NBFlashlight.Instance.ForceOff();
            night.PlayPowerDown();
            Card = " "; CardAlpha = 1f;
            yield return new WaitForSeconds(1.6f);
            string line = NBLoc.T("end_late_line");
            for (int i = 1; i <= line.Length; i++)
            {
                Card = line.Substring(0, i) + "_";
                if (line[i - 1] != ' ') night.PlayClick();
                yield return new WaitForSeconds(Random.Range(0.08f, 0.16f));
            }
            Card = line;
            yield return new WaitForSeconds(2.5f);
            Card = null;
            night.InCutscene = false;
            night.EndStory(NBLoc.T("end_late_t"), NBLoc.T("tbc"));
        }
    }
}
