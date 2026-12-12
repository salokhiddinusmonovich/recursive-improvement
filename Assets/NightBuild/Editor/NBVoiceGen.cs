using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace NightBuild.EditorTools
{
    /// Generates UNIT-7's voice lines with ElevenLabs, for every language.
    /// Reads the API key from <project>/.elevenlabs_key (git-ignored, never logged).
    /// Batch: Unity -batchmode -projectPath . -executeMethod NightBuild.EditorTools.NBVoiceGen.GenerateFromCommandLine
    /// Optional args: -nbVoice <voice_id>  -nbPlayerVoice <voice_id>  -nbModel <model_id>  -nbLangs en,ru,uz  -nbForce  -nbOnly robot|player
    /// The engineer's lines (p_*, note_b*) go to Resources/Voice/<lang>/player/ with a second voice.
    /// Lines that fail (quota used up) can be filled in for free with tools/free_voices.py.
    public static class NBVoiceGen
    {
        const string DefaultModel = "eleven_v3";
        const string FallbackModel = "eleven_multilingual_v2";

        [MenuItem("Night Build/Generate Voice Lines (ElevenLabs)")]
        public static void GenerateMenu() { Generate(null, null, "en,ru,uz", false); }

        const string DefaultPlayerVoice = "TxGEqnHWrfWFTfGW9XjX"; // premade "Josh" (young male); override with -nbPlayerVoice
        static string playerVoice, only;

        public static void GenerateFromCommandLine()
        {
            int code = 0;
            try
            {
                string voice = Arg("-nbVoice"), model = Arg("-nbModel"), langs = Arg("-nbLangs") ?? "en,ru,uz";
                playerVoice = Arg("-nbPlayerVoice"); only = Arg("-nbOnly");
                bool force = Environment.GetCommandLineArgs().Length > 0 && Array.IndexOf(Environment.GetCommandLineArgs(), "-nbForce") >= 0;
                code = Generate(voice, model, langs, force) ? 0 : 1;
            }
            catch (Exception e) { Debug.LogError("NB voice: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static bool Generate(string voiceId, string model, string langs, bool force)
        {
            string keyPath = Path.Combine(Directory.GetCurrentDirectory(), ".elevenlabs_key");
            if (!File.Exists(keyPath)) { Debug.LogError("NB voice: .elevenlabs_key not found in the project folder."); return false; }
            string key = File.ReadAllText(keyPath).Trim();
            if (key.Length < 20 || key.Contains(" ") || key == "YOUR_KEY") { Debug.LogError("NB voice: .elevenlabs_key does not look like a real key."); return false; }
            if (string.IsNullOrEmpty(voiceId)) voiceId = "pNInz6obpgDQGcFmaJgB"; // premade "Adam" (deep male); override with -nbVoice
            if (string.IsNullOrEmpty(model)) model = DefaultModel;

            int ok = 0, fail = 0, skipped = 0;
            foreach (var lang in langs.Split(','))
            {
                int li = Array.IndexOf(NBLoc.LangCodes, lang.Trim());
                if (li < 0) continue;
                string dir = $"Assets/NightBuild/Resources/Voice/{NBLoc.LangCodes[li]}";
                Directory.CreateDirectory(dir);
                foreach (var k in NBLoc.VoiceKeys())
                {
                    if (only == "player") break;
                    if (k == "v_name") continue; // contains the player's name, voiced as v_name_novoice
                    string path = $"{dir}/{k}.mp3";
                    if (!force && (File.Exists(path) || File.Exists(path.Replace(".mp3", ".wav")))) { skipped++; continue; }
                    string text = Speakable(NBLoc.Raw(k, li), li);
                    byte[] audio = Request(key, voiceId, model, text, NBLoc.LangCodes[li]);
                    if (audio == null && model != FallbackModel && li != 2) audio = Request(key, voiceId, FallbackModel, text, NBLoc.LangCodes[li]);
                    if (audio == null) { fail++; Debug.LogWarning($"NB voice: failed {lang}/{k}"); continue; }
                    File.WriteAllBytes(path, audio);
                    ok++;
                }

                // the engineer: inner thoughts and notes read aloud, in a second voice
                if (only == "robot") continue;
                string pdir = dir + "/player";
                Directory.CreateDirectory(pdir);
                string pv = string.IsNullOrEmpty(playerVoice) ? DefaultPlayerVoice : playerVoice;
                foreach (var k in NBLoc.PlayerVoiceKeys())
                {
                    if (!force && (File.Exists($"{pdir}/{k}.mp3") || File.Exists($"{pdir}/{k}.wav"))) { skipped++; continue; }
                    string raw = NBLoc.Raw(k, li);
                    string text = raw == raw.ToUpperInvariant() ? Speakable(raw, li) : raw; // UNIT-7's all-caps note
                    byte[] audio = Request(key, pv, model, text, NBLoc.LangCodes[li], true);
                    if (audio == null && model != FallbackModel && li != 2) audio = Request(key, pv, FallbackModel, text, NBLoc.LangCodes[li], true);
                    if (audio == null) { fail++; Debug.LogWarning($"NB voice: failed {lang}/player/{k}"); continue; }
                    File.WriteAllBytes($"{pdir}/{k}.mp3", audio);
                    ok++;
                }
            }
            AssetDatabase.Refresh();
            Debug.Log($"NB voice: generated {ok}, skipped {skipped}, failed {fail}");
            return fail == 0;
        }

        /// TTS reads ALL CAPS as shouting or spells it, so use sentence case, and give v3 a delivery tag.
        static string Speakable(string s, int lang)
        {
            var culture = lang == 1 ? new System.Globalization.CultureInfo("ru-RU") : System.Globalization.CultureInfo.InvariantCulture;
            string lower = s.ToLower(culture).Replace("unit-7", "Unit-7").Replace("юнит-7", "Юнит-7").Replace("yunit-7", "Yunit-7");
            var sb = new StringBuilder(lower.Length);
            bool cap = true;
            foreach (char c in lower)
            {
                if (cap && char.IsLetter(c)) { sb.Append(char.ToUpper(c, culture)); cap = false; }
                else sb.Append(c);
                if (c == '.' || c == '?' || c == '!') cap = true;
            }
            return sb.ToString();
        }

        static byte[] Request(string apiKey, string voiceId, string model, string text, string lang, bool player = false)
        {
            string url = $"https://api.elevenlabs.io/v1/text-to-speech/{voiceId}?output_format=mp3_44100_128";
            string payloadText = model == "eleven_v3" ? (player ? "[nervous] [quietly] " : "[whispers] [slowly] ") + text : text;
            string json = "{\"text\":" + JsonString(payloadText) + ",\"model_id\":\"" + model + "\",\"language_code\":\"" + lang +
                          "\",\"voice_settings\":{\"stability\":0.5,\"similarity_boost\":0.75,\"style\":0.3}}";
            using (var req = new UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Accept", "audio/mpeg");
                req.SetRequestHeader("xi-api-key", apiKey);
                req.timeout = 90;
                var op = req.SendWebRequest();
                while (!op.isDone) System.Threading.Thread.Sleep(50);
                if (req.result != UnityWebRequest.Result.Success)
                {
                    string body = req.downloadHandler != null ? req.downloadHandler.text : "";
                    if (body.Length > 300) body = body.Substring(0, 300);
                    Debug.LogWarning($"NB voice: HTTP {req.responseCode} ({model}, {lang}): {body}");
                    return null;
                }
                return req.downloadHandler.data;
            }
        }

        static string JsonString(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    default: if (c < 32) sb.Append(' '); else sb.Append(c); break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
