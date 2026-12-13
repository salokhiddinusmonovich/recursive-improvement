using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Short first-person "doing it for real" beats, no hands: the camera turns and pushes in to what you handle,
    /// the object moves physically (slides, seats, turns), with its own sounds, then the camera lets go.
    public static class NBRealUse
    {
        static void Snd(string clip, Vector3 at, float v, float pitch = 1f)
        {
            var c = NBSoundtrack.Clip(clip); if (c != null) NBSoundtrack.Play3D(c, at, v, pitch * Random.Range(0.96f, 1.04f), 12f, 0.5f);
        }
        static void Tick(Vector3 at, float v, float pitch) { NBHuntAudio.Spatial(NBAudio.KeyClick(), at, v, pitch * Random.Range(0.95f, 1.05f)); }

        static Transform Look(NBPlayer p, Vector3 at)
        {
            var go = new GameObject("NBRealUseLook"); go.transform.position = at;
            p.InputLocked = true; p.FocusOn(go.transform, 7f);
            return go.transform;
        }
        static void Let(NBPlayer p, Transform look) { p.ClearFocus(); p.Zoom = 0f; p.InputLocked = false; if (look != null) Object.Destroy(look.gameObject); }

        static float Ease(float t) => t * t * (3f - 2f * t);

        /// Picking a small thing up: it rises to the camera, turns once in front of your eyes, then goes in the pocket.
        public static IEnumerator Inspect(NBPlayer p, Transform item, string sound = null)
        {
            if (NBFPActions.On) { yield return NBFPActions.Pickup(p, item, sound); yield break; }   // real hands (Scripts/FP)
            // review item 21: the camera is never locked or turned; you keep walking and looking. Move the mouse to put it away.
            if (item == null) yield break;
            var cam = p.cam.transform;
            Transform look = null;
            Vector3 a = item.position; Quaternion ra = item.rotation;
            Quaternion cam0 = cam.rotation;
            bool Cancel() => Quaternion.Angle(cam0, cam.rotation) > 25f;
            if (sound != null) Snd(sound, a, 0.6f);
            for (float t = 0; t < 0.45f; t += Time.deltaTime)
            {
                float k = Ease(t / 0.45f);
                Vector3 hold = cam.position + cam.forward * 0.42f - cam.up * 0.06f;
                item.position = Vector3.Lerp(a, hold, k);
                item.rotation = Quaternion.Slerp(ra, Quaternion.LookRotation(-cam.forward, cam.up), k);
                yield return null;
            }
            for (float t = 0; t < 0.9f && !Cancel(); t += Time.deltaTime)
            {
                item.position = cam.position + cam.forward * 0.42f - cam.up * 0.06f + cam.right * Mathf.Sin(t * 2f) * 0.01f;
                item.Rotate(cam.up, 160f * Time.deltaTime, Space.World);
                item.Rotate(cam.right, Mathf.Sin(t * 3f) * 25f * Time.deltaTime, Space.World);
                yield return null;
            }
            for (float t = 0; t < 0.25f; t += Time.deltaTime) { item.position += (-cam.up * 1.2f + cam.right * 0.3f) * Time.deltaTime; yield return null; }
            Object.Destroy(item.gameObject);
        }

        /// One fuse into its holder: the camera leans in, the ceramic fuse slides in from in front, seats with a snap,
        /// a spark, a buzz, and the slot's lamp comes on.
        public static IEnumerator SeatFuse(NBPlayer p, Transform socket, int index)
        {
            if (NBFPActions.On) { yield return NBFPActions.SeatFuse(p, socket, index); yield break; }   // real hands (Scripts/FP)
            Vector3 s = socket.position;
            Vector3 toCam = p.cam.transform.position - s; toCam.y = 0f; toCam = toCam.sqrMagnitude > 1e-4f ? toCam.normalized : Vector3.back;
            // no camera lock/turn (review item 21): your feet are held while your hands are in the panel; look away and it pauses
            Transform look = null; p.MoveLocked = true;
            yield return new WaitForSeconds(index == 0 ? 0.25f : 0.1f);

            // the fuse: a white ceramic body with brass caps
            var fuse = new GameObject("CeramicFuse_" + index).transform;
            var white = NBMat.Lit(new Color(0.82f, 0.8f, 0.74f), 0f, 0.55f);
            var brass = NBMat.Lit(new Color(0.62f, 0.5f, 0.28f), 0.9f, 0.55f);
            GameObject Part(PrimitiveType t, Vector3 lp, Vector3 sc, Material m)
            {
                var g = GameObject.CreatePrimitive(t); Object.Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(fuse, false); g.transform.localPosition = lp; g.transform.localScale = sc; g.GetComponent<Renderer>().sharedMaterial = m; return g;
            }
            Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.026f, 0.022f, 0.026f), white);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.026f, 0), new Vector3(0.022f, 0.005f, 0.022f), brass);
            Part(PrimitiveType.Cylinder, new Vector3(0, -0.026f, 0), new Vector3(0.022f, 0.005f, 0.022f), brass);
            fuse.rotation = Quaternion.LookRotation(Vector3.up, toCam) * Quaternion.Euler(90f, 0, 0);
            Vector3 start = s + toCam * 0.16f + Vector3.down * 0.02f;
            for (float t = 0; t < 0.4f; )
            {
                bool facing = Vector3.Dot(p.cam.transform.forward, (s - p.cam.transform.position).normalized) > 0.5f;
                if (facing) t += Time.deltaTime;
                float k = Ease(t / 0.4f);
                fuse.position = Vector3.Lerp(start, s + toCam * 0.012f, k);
                yield return null;
            }
            // the last push: it bites, then snaps home
            for (float t = 0; t < 0.12f; t += Time.deltaTime) { fuse.position = s + toCam * Mathf.Lerp(0.012f, 0f, t / 0.12f) + Random.insideUnitSphere * 0.0008f; yield return null; }
            fuse.position = s; fuse.SetParent(socket, true);
            if (!NBRealAudio.PlayIx("nb_ix_fuse_insert", s, 1f)) Tick(s, 1f, 0.55f);
            p.Shake(0.05f);
            // spark + buzz
            var spark = new GameObject("Spark").AddComponent<Light>(); spark.type = LightType.Point; spark.color = new Color(0.75f, 0.85f, 1f); spark.range = 1.5f; spark.intensity = 6f;
            spark.transform.position = s + toCam * 0.03f;
            Snd("Recorded/nb_rec_buzz_electric_01", s, 0.5f, 1.2f);
            for (float t = 0; t < 0.12f; t += Time.deltaTime) { spark.intensity = Random.Range(2f, 8f) * (1f - t / 0.12f); yield return null; }
            Object.Destroy(spark.gameObject);
            // the slot's lamp
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(lamp.GetComponent<Collider>()); lamp.name = "FuseLamp_" + index;
            lamp.transform.position = s + Vector3.up * 0.07f + toCam * 0.01f; lamp.transform.localScale = Vector3.one * 0.014f; lamp.transform.SetParent(socket, true);
            var lm = new Material(NBMat.Lit(new Color(0.2f, 0.6f, 0.2f), 0f, 0.8f)); lm.EnableKeyword("_EMISSION"); lm.SetColor("_EmissionColor", new Color(0.3f, 1.4f, 0.3f));
            lamp.GetComponent<Renderer>().sharedMaterial = lm;
            yield return new WaitForSeconds(0.3f);
            p.MoveLocked = false;
            Debug.Log($"NBREALUSE fuse {index} seated");
        }

        /// A fuse already in its holder (continue from a save).
        public static void PlaceSeated(Transform socket, int index)
        {
            var fuse = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.Destroy(fuse.GetComponent<Collider>()); fuse.name = "CeramicFuse_" + index;
            fuse.transform.SetParent(socket, false); fuse.transform.localScale = new Vector3(0.026f, 0.022f, 0.026f); fuse.transform.localRotation = Quaternion.Euler(90f, 0, 0);
            fuse.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.82f, 0.8f, 0.74f), 0f, 0.55f);
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(lamp.GetComponent<Collider>()); lamp.name = "FuseLamp_" + index;
            lamp.transform.SetParent(socket, false); lamp.transform.localPosition = Vector3.up * 0.07f; lamp.transform.localScale = Vector3.one * 0.014f;
            var lm = new Material(NBMat.Lit(new Color(0.2f, 0.6f, 0.2f), 0f, 0.8f)); lm.EnableKeyword("_EMISSION"); lm.SetColor("_EmissionColor", new Color(0.3f, 1.4f, 0.3f));
            lamp.GetComponent<Renderer>().sharedMaterial = lm;
        }

        /// A key into a lock: it slides into the keyhole and turns 90 degrees in two jerky steps, the latch clacks.
        public static IEnumerator TurnKey(NBPlayer p, Vector3 keyhole, Vector3 doorNormal)
        {
            if (NBFPActions.On) { yield return NBFPActions.TurnKey(p, keyhole, doorNormal); yield break; }   // real hands, camera stays free (Scripts/FP)
            var look = Look(p, keyhole); p.Zoom = 0.6f;
            yield return new WaitForSeconds(0.3f);
            var key = new GameObject("TurnKey").transform;
            var steel = NBMat.Lit(new Color(0.55f, 0.53f, 0.48f), 0.85f, 0.6f);
            GameObject Part(Vector3 lp, Vector3 sc)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(key, false); g.transform.localPosition = lp; g.transform.localScale = sc; g.GetComponent<Renderer>().sharedMaterial = steel; return g;
            }
            Part(new Vector3(0, 0, 0.05f), new Vector3(0.006f, 0.012f, 0.07f));      // shank
            Part(new Vector3(0, -0.008f, 0.075f), new Vector3(0.004f, 0.01f, 0.012f)); // bit
            Part(new Vector3(0, 0, 0.0f), new Vector3(0.006f, 0.035f, 0.03f));       // bow
            key.rotation = Quaternion.LookRotation(-doorNormal, Vector3.up);
            Vector3 outside = keyhole + doorNormal * 0.14f, home = keyhole + doorNormal * 0.012f;
            for (float t = 0; t < 0.45f; t += Time.deltaTime)
            {
                float k = Ease(t / 0.45f);
                key.position = Vector3.Lerp(outside, home, k) + (k < 0.9f ? Vector3.zero : Random.insideUnitSphere * 0.0006f);
                yield return null;
            }
            if (!NBRealAudio.PlayIx("nb_ix_key_insert", keyhole, 0.9f)) { Tick(keyhole, 0.35f, 1.6f); Tick(keyhole, 0.25f, 1.9f); }   // the pins scrape
            for (int step = 0; step < 2; step++)
            {
                yield return new WaitForSeconds(0.18f);
                Quaternion r0 = key.rotation, r1 = key.rotation * Quaternion.Euler(0, 0, 45f);
                for (float t = 0; t < 0.12f; t += Time.deltaTime) { key.rotation = Quaternion.Slerp(r0, r1, Ease(t / 0.12f)); yield return null; }
                key.rotation = r1; if (step == 1 && NBRealAudio.PlayIx("nb_ix_key_turn_unlock", keyhole, 1f)) { } else Tick(keyhole, 0.9f, step == 0 ? 0.8f : 0.5f);
            }
            Snd("Recorded/nb_rec_hatch_close_01", keyhole, 0.45f, 1.3f);   // the latch
            p.Shake(0.04f);
            yield return new WaitForSeconds(0.35f);
            Object.Destroy(key.gameObject);
            Let(p, look);
        }
    }
}
