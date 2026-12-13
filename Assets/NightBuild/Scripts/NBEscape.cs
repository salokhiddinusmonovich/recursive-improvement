using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// The loading-dock escape, first person, ~13 s, fully scripted:
    /// unlock -> the 6 m doors grind open into fog -> a crash behind -> UNIT-7 sprints down the hall ->
    /// out, spin, shove the doors shut -> it slams into them -> crowbar through the handles ->
    /// it hammers, fingers through the gap -> silence -> back away, turn to the street.
    /// Camera moves are eased (no linear lerps) with a layer of handheld noise and impulse shakes.
    public static class NBEscape
    {
        public static bool Running { get; private set; }
        public static string Beat = "";

        static float EaseInOut(float t) { t = Mathf.Clamp01(t); return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f; }
        static float EaseOut(float t) { t = Mathf.Clamp01(t); return 1f - Mathf.Pow(1f - t, 3f); }
        static float EaseIn(float t) { t = Mathf.Clamp01(t); return t * t * t; }
        static float EaseOutBack(float t) { t = Mathf.Clamp01(t); const float c1 = 1.4f, c3 = c1 + 1f; return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f); }

        struct Shot { public Vector3 pos; public float yaw, pitch; public Shot(Vector3 p, float y, float pi) { pos = p; yaw = y; pitch = pi; } }

        public static IEnumerator Run(NBInstGame game, NBPlayer player, Transform gate, Transform gateL, Transform gateR, Transform crowbar)
        {
            Running = true;
            var hunter = NBHunter.Current;
            if (hunter != null) hunter.Active = false;
            player.InputLocked = true;
            Transform robot = hunter != null ? hunter.transform : null;
            var skin = robot != null ? robot.GetComponentInChildren<NBRobotSkin>() : null;
            Vector3 G = gate.position;                       // door centre, floor level
            float noiseSeed = Random.value * 100f;
            float effort = 0.3f;                              // handheld wobble amount, follows the action
            Shot cur = new Shot(player.transform.position, player.transform.eulerAngles.y, 0f);

            void Apply(Shot s)
            {
                float tt = Time.time * 1.7f + noiseSeed;
                float ny = (Mathf.PerlinNoise(tt, 0.3f) - 0.5f) * 2.4f * effort;
                float np = (Mathf.PerlinNoise(0.7f, tt) - 0.5f) * 1.8f * effort;
                player.Teleport(s.pos, s.yaw + ny, s.pitch + np);
                cur = s;
            }
            IEnumerator Move(Shot to, float dur, System.Func<float, float> ease, System.Action<float> each = null)
            {
                Shot a = cur;
                for (float t = 0; t < dur; t += Time.deltaTime)
                {
                    float k = ease(t / dur);
                    Apply(new Shot(Vector3.LerpUnclamped(a.pos, to.pos, k), a.yaw + Mathf.DeltaAngle(a.yaw, to.yaw) * k, Mathf.LerpUnclamped(a.pitch, to.pitch, k)));
                    each?.Invoke(t / dur);
                    yield return null;
                }
                Apply(to); each?.Invoke(1f);
            }
            void Leaves(float deg) { if (gateL != null) gateL.localRotation = Quaternion.Euler(0, deg, 0); if (gateR != null) gateR.localRotation = Quaternion.Euler(0, -deg, 0); }
            void S3(string clip, Vector3 at, float v, float pitch = 1f) { var c = NBSoundtrack.Clip(clip); if (c != null) NBSoundtrack.Play3D(c, at, v, pitch, 40f, 1.5f); }
            void S2(string clip, float v) => NBSoundtrack.Play2D(clip, v);

            // ---------- A. unlock (look down at the lock, keys jingle, a heavy clunk) ----------
            Beat = "unlock";
            Debug.Log("NBESCAPE unlock");
            yield return Move(new Shot(new Vector3(G.x - 0.05f, 0f, G.z + 0.75f), 180f, 26f), 1.0f, EaseInOut);
            S3("Recorded/nb_rec_step_concrete_01", G + Vector3.up * 1.4f, 0.4f, 1.6f);
            yield return new WaitForSeconds(0.35f);
            NBRealAudio.PlayIx("nb_ix_key_insert", G + Vector3.up * 1.2f, 1f, 20f);
            yield return new WaitForSeconds(0.25f);
            if (!NBRealAudio.PlayIx("nb_ix_gate_chain_unlock", G + Vector3.up * 1.2f, 1f, 30f)) S3("Robot/nb_robot_freeze_lock", G + Vector3.up * 1.4f, 1f, 0.7f);
            player.Shake(0.15f);
            if (gate.Find("Lock") is Transform lk) lk.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.3f);

            // ---------- B. the doors grind open: stuck, a jolt, then slow heavy swing; cold fog pours in ----------
            Beat = "open";
            Debug.Log("NBESCAPE open");
            var col = gate.GetComponent<Collider>(); if (col != null) col.enabled = false;
            if (!NBRealAudio.PlayIx("nb_ix_gate_open", G + Vector3.up * 2.5f, 1f, 40f)) S3("Recorded/nb_rec_hydraulic_01", G + Vector3.up * 3f, 1f, 0.55f);
            S3("Ambience/nb_os_metal_creak_01", G + Vector3.up * 2f, 1f, 0.7f);
            S2("Scare/nb_breath_panic_loop", 0.25f);
            bool oldFog = RenderSettings.fog; Color oldFogC = RenderSettings.fogColor; float oldD = RenderSettings.fogDensity; var oldMode = RenderSettings.fogMode;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = new Color(0.2f, 0.23f, 0.28f);
            effort = 1f;
            float openDur = 3.2f;
            for (float t = 0; t < openDur; t += Time.deltaTime)
            {
                float u = t / openDur;
                // first 0.6 s it barely gives (strain), a jolt at 0.6 s, then a slow eased swing to 72 degrees
                float deg = u < 0.19f ? Mathf.Sin(u * 90f) * 1.2f : 1.2f + 70.8f * EaseInOut((u - 0.19f) / 0.81f);
                Leaves(deg);
                if (t < 0.6f && t + Time.deltaTime >= 0.6f) { player.Shake(0.5f); S3("Recorded/nb_rec_impact_scare_01", G + Vector3.up * 2f, 0.5f, 0.6f); }
                RenderSettings.fogDensity = Mathf.Lerp(0.0f, 0.045f, EaseIn(u));
                // the camera leans into the push and rocks with each heave
                float heave = Mathf.Sin(t * 4.2f) * (1f - u) * 0.6f;
                Apply(new Shot(new Vector3(G.x - 0.05f, 0f, G.z + Mathf.Lerp(0.75f, 0.35f, EaseInOut(u))), 180f + heave * 2.5f, Mathf.Lerp(26f, 2f, EaseInOut(Mathf.Min(1f, u * 2.2f))) + heave));
                yield return null;
            }
            effort = 0.5f;
            yield return new WaitForSeconds(0.35f);

            // ---------- C. a crash far behind: the camera whips round ----------
            Beat = "crash";
            Debug.Log("NBESCAPE crash");
            Vector3 hallFar = new Vector3(G.x, 0f, G.z + 22f);
            S3("Ambience/nb_os_door_slam_far", hallFar + Vector3.up * 3f, 1f, 0.8f);
            Light eye = null;
            if (robot != null)
            {
                robot.position = hallFar; robot.rotation = Quaternion.Euler(0, 180f, 0);
                if (skin != null) skin.PlayClip("Chase_Run", -1f, false, 1f, true);
                eye = new GameObject("EscapeEyeFlare").AddComponent<Light>();
                eye.type = LightType.Point; eye.color = new Color(1f, 0.1f, 0.05f); eye.range = 2.2f; eye.intensity = 0f;
                var head = skin != null && skin.jawBone != null ? skin.jawBone.parent : robot;
                eye.transform.SetParent(head, false); eye.transform.localPosition = Vector3.forward * 0.12f;
            }
            float robotSpeed = 0f;
            System.Action<float> runRobot = _ =>
            {
                if (robot == null) return;
                robotSpeed = Mathf.MoveTowards(robotSpeed, 5.4f, Time.deltaTime * 9f);   // it accelerates, it doesn't pop to speed
                if (skin != null) skin.Speed = Mathf.Max(0.35f, robotSpeed / skin.NaturalSpeed("Chase_Run"));    // stride matched to ground speed: no foot sliding
                Vector3 p = robot.position; p.z = Mathf.Max(G.z + 0.6f, p.z - robotSpeed * Time.deltaTime); robot.position = p;
                if (eye != null) eye.intensity = Mathf.MoveTowards(eye.intensity, 2.5f + Mathf.Sin(Time.time * 40f) * 0.6f, Time.deltaTime * 20f);
                if (Time.frameCount % 17 == 0) S3("Robot/nb_robot_run_0" + Random.Range(1, 5), robot.position, 0.9f);
            };
            yield return Move(new Shot(cur.pos, 0f, 3f), 0.75f, EaseOutBack, runRobot);
            Beat = "robot";
            S2("Scare/nb_chase_start", 0.9f);
            player.Shake(0.25f);
            effort = 0.8f;
            for (float t = 0; t < 0.9f; t += Time.deltaTime) { runRobot(0); Apply(new Shot(cur.pos + new Vector3(0, 0, -Time.deltaTime * 0.25f), cur.yaw, cur.pitch)); yield return null; }

            // ---------- D. turn and run out through the gap ----------
            Beat = "run";
            Debug.Log("NBESCAPE run");
            effort = 1.2f;
            yield return Move(new Shot(new Vector3(G.x, 0f, G.z - 1.5f), 180f, 4f), 0.95f, EaseInOut, runRobot);
            // spin round to face the doors
            yield return Move(new Shot(new Vector3(G.x, 0f, G.z - 1.65f), 0f, 6f), 0.45f, EaseOut, runRobot);

            // ---------- E. shove the doors shut ----------
            Beat = "shut";
            Debug.Log("NBESCAPE shut");
            S2("Scare/nb_breath_hold_release", 0.6f);
            S3("Ambience/nb_os_metal_creak_01", G + Vector3.up * 2f, 1f, 1.1f);
            yield return Move(new Shot(new Vector3(G.x, 0f, G.z - 0.62f), 0f, 4f), 0.8f, EaseIn, u =>
            {
                runRobot(u);
                Leaves(72f * (1f - EaseIn(u)));
                if (u > 0.9f) player.Shake(0.6f);
            });
            Leaves(0f);
            S3("Recorded/nb_rec_hatch_close_01", G + Vector3.up * 2f, 1f, 0.6f);
            player.Shake(0.8f);

            // ---------- F. it slams into them: the doors buckle toward you ----------
            while (robot != null && robot.position.z > G.z + 0.65f) { runRobot(0); yield return null; }
            Beat = "slam";
            Debug.Log("NBESCAPE slam");
            if (robot != null) { robot.position = new Vector3(G.x, 0f, G.z + 0.55f); if (skin != null) skin.PlayClip("Lunge_Scare", 0.6f); }
            S3("Recorded/nb_rec_impact_scare_01", G + Vector3.up * 2f, 1f, 0.7f);
            S2("Scare/nb_scare_sting_01", 1f);
            player.Shake(1.6f); player.Punch(1f);
            Vector3 knocked = new Vector3(G.x, 0f, G.z - 1.0f);
            yield return Move(new Shot(knocked, 3f, 1f), 0.35f, EaseOut, u => Leaves(-6f * Mathf.Sin(u * Mathf.PI) * (1f - u * 0.5f)));
            Leaves(-2f);

            // ---------- G. the crowbar: grab it, slide it through both handles (close-up) ----------
            Beat = "bar";
            Debug.Log("NBESCAPE bar");
            effort = 0.9f;
            Vector3 handles = new Vector3(G.x, 1.35f, G.z - 0.17f);
            if (crowbar != null) { crowbar.position = new Vector3(G.x + 1.4f, 1.35f, G.z - 0.24f); crowbar.rotation = Quaternion.Euler(0, 0, 90f) * Quaternion.Euler(-12f, 0, 0); }
            yield return Move(new Shot(new Vector3(G.x + 0.35f, 0f, G.z - 0.95f), -12f, 34f), 0.45f, EaseInOut);
            S3("Robot/nb_robot_freeze_lock", handles, 0.6f, 1.4f);
            yield return Move(new Shot(new Vector3(G.x + 0.2f, 0f, G.z - 0.85f), -6f, 36f), 0.55f, EaseOut, u =>
            {
                if (crowbar != null) crowbar.position = Vector3.Lerp(new Vector3(G.x + 1.4f, 1.35f, G.z - 0.24f), new Vector3(G.x + 0.1f, 1.35f, G.z - 0.24f), EaseOut(u));
            });
            S3("Robot/nb_robot_freeze_lock", handles, 1f, 0.8f);
            player.Shake(0.35f);
            Leaves(0f);

            // ---------- H. it hammers; fingers poke through the gap; the bar holds ----------
            Beat = "hammer";
            Debug.Log("NBESCAPE hammer");
            var fingers = new GameObject("EscapeFingers").transform;
            fingers.position = new Vector3(G.x, 1.75f, G.z + 0.05f);
            var fm = NBMat.Lit(new Color(0.13f, 0.13f, 0.14f), 0.5f, 0.7f);
            for (int i = 0; i < 3; i++)
            {
                var f = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(f.GetComponent<Collider>());
                f.transform.SetParent(fingers, false); f.transform.localPosition = new Vector3(0, i * -0.055f, -0.06f); f.transform.localScale = new Vector3(0.018f, 0.022f, 0.12f);
                f.GetComponent<Renderer>().sharedMaterial = fm;
            }
            float[] hits = { 0.25f, 0.85f, 1.35f, 2.05f };
            int hi = 0, wind = 0;
            if (robot != null) { robot.position = new Vector3(G.x, 0f, G.z + 0.6f); robot.rotation = Quaternion.Euler(0, 180f, 0); }
            for (float t = 0; t < 3.0f; t += Time.deltaTime)
            {
                // each blow is animated behind the doors: wind up 0.3 s before, the arm swing lands on the impact sound
                if (wind < hits.Length && t >= hits[wind] - 0.3f) { wind++; if (skin != null) skin.PlayClip("Lunge_Scare", 0.45f, true); }
                if (robot != null) robot.position = new Vector3(G.x, 0f, G.z + 0.6f + (hi > 0 ? Mathf.Exp(-(t - hits[hi - 1]) * 6f) * 0.08f : 0f));
                if (hi < hits.Length && t >= hits[hi])
                {
                    hi++;
                    S3("Recorded/nb_rec_impact_scare_01", G + Vector3.up * 2f, 1f, 0.6f + Random.Range(0f, 0.15f));
                    player.Shake(0.9f);
                }
                float since = hi > 0 ? t - hits[hi - 1] : 9f;
                float flex = Mathf.Exp(-since * 9f) * Mathf.Sin(since * 40f) * 3f;   // a damped spring: metal flexes and rings
                Leaves(-Mathf.Abs(flex));
                // fingers: in after the 2nd hit, scrabble, pull back before the silence
                float fin = Mathf.Clamp01((t - 0.9f) / 0.25f) * (1f - Mathf.Clamp01((t - 2.5f) / 0.3f));
                fingers.position = new Vector3(G.x + Mathf.Sin(t * 13f) * 0.01f, 1.75f, G.z + 0.05f - 0.2f * EaseOut(fin));
                for (int i = 0; i < fingers.childCount; i++) fingers.GetChild(i).localRotation = Quaternion.Euler(Mathf.Sin(t * 17f + i) * 25f * fin, 0, 0);
                // the camera eases back out of the close-up while it hammers
                float b = EaseInOut(t / 3f);
                Apply(new Shot(Vector3.Lerp(new Vector3(G.x + 0.2f, 0f, G.z - 0.85f), new Vector3(G.x, 0f, G.z - 2.2f), b), Mathf.Lerp(-6f, 0f, b), Mathf.Lerp(36f, 6f, b)));
                yield return null;
            }
            Object.Destroy(fingers.gameObject);

            // ---------- I. silence; back away; turn to the street ----------
            Beat = "silence";
            Debug.Log("NBESCAPE silence");
            if (robot != null) { robot.position = new Vector3(G.x, -50f, G.z + 20f); }
            if (eye != null) Object.Destroy(eye.gameObject);
            effort = 0.35f;
            yield return Move(new Shot(new Vector3(G.x, 0f, G.z - 3.0f), 0f, 4f), 1.3f, EaseInOut);
            yield return new WaitForSeconds(0.5f);
            yield return Move(new Shot(new Vector3(G.x, 0f, G.z - 3.6f), 180f, 0f), 1.2f, EaseInOut);
            Beat = "street";
            Debug.Log("NBESCAPE done");
            Running = false;
        }
    }
}
