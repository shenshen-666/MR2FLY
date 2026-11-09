#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MR2FLY.Gameplay.Editor
{
    /// <summary>
    /// 飛行邊界音效：把軍官語音（Windows 內建 zh-TW 語音 Zhiwei 合成，放在 .scratch/boundary/tts）做成無線電質感
    /// （300～3200Hz 頻寬、輕微失真、底噪與爆音、開關話筒聲），並合成邊界警報、飛彈鎖定警告、飛彈引擎聲。
    /// 輸出到 Assets/MR2FLY/Gameplay/Audio/Boundary。語音是暫代用，之後可換成真人錄音（檔名相同即可）。
    /// </summary>
    public static class MR2FLYBoundaryAudioBaker
    {
        const string Source = ".scratch/boundary/tts";
        public const string Output = "Assets/MR2FLY/Gameplay/Audio/Boundary";
        const int Rate = 22050;
        static readonly System.Random random = new System.Random(4242);

        [MenuItem("MR2FLY/Audio/Bake Flight Boundary Audio (飛行邊界音效)")]
        public static void BakeMenu() => Debug.Log(Bake());

        public static string Bake()
        {
            Directory.CreateDirectory(Output);
            staticBed = squelch = null;   // 每次重新讀對講機音效
            var report = new StringBuilder();
            // 優先使用 VoiceSource 裡的英文真人感語音（ElevenLabs「Jerry B. - Gruff and Gritty Commander」，嚴厲警告口吻）；
            // 沒有才退回 Windows 中文 TTS
            var voices = Directory.Exists(VoiceSource) ? Directory.GetFiles(VoiceSource, "voice_*.mp3").OrderBy(f => f).ToArray() : new string[0];
            if (voices.Length > 0)
                foreach (var file in voices)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(file.Replace('\\', '/'));
                    if (clip == null) continue;
                    var voice = Radio(Resample(ClipSamples(clip), clip.frequency, Rate));
                    string name = "radio_" + Path.GetFileNameWithoutExtension(file).Replace("voice_", "");
                    WriteWav($"{Output}/{name}.wav", voice);
                    report.AppendLine($"{name}.wav {voice.Length / (float)Rate:F1}s（{Path.GetFileName(file)}）");
                }
            else
                foreach (var file in Directory.GetFiles(Source, "*.wav").OrderBy(f => f))
                {
                    var voice = Radio(Resample(ReadWav(file, out int rate), rate, Rate));
                    string name = "radio_" + Path.GetFileNameWithoutExtension(file).Replace("boundary_", "");
                    WriteWav($"{Output}/{name}.wav", voice);
                    report.AppendLine($"{name}.wav {voice.Length / (float)Rate:F1}s");
                }
            WriteWav($"{Output}/missile_warning.wav", MissileWarning()); report.AppendLine("missile_warning.wav（飛彈鎖定警告，可循環）");
            WriteWav($"{Output}/missile_motor.wav", Motor()); report.AppendLine("missile_motor.wav（飛彈引擎，可循環）");
            Directory.CreateDirectory(DroneHitOutput);
            for (int v = 0; v < 4; v++) WriteWav($"{DroneHitOutput}/drone_hit_{v + 1}.wav", DroneHit(v));
            report.AppendLine("drone_hit_1～4.wav（無人機受擊，執行時隨機挑一種）");
            AssetDatabase.Refresh();
            foreach (var path in Directory.GetFiles(Output, "*.wav").Concat(Directory.GetFiles(DroneHitOutput, "*.wav")))
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath(path.Replace('\\', '/'));
                if (importer == null) continue;
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = .7f;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.SaveAndReimport();
            }
            return report.ToString();
        }

        public const string VoiceSource = "Assets/MR2FLY/Gameplay/Audio/Boundary/VoiceSource";

        /// <summary>讀出 AudioClip 的單聲道樣本（多聲道平均）；匯入設定需可讀取（DecompressOnLoad）。</summary>
        static float[] ClipSamples(AudioClip clip)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip));
            if (importer != null && importer.defaultSampleSettings.loadType != AudioClipLoadType.DecompressOnLoad)
            {
                var s = importer.defaultSampleSettings; s.loadType = AudioClipLoadType.DecompressOnLoad; importer.defaultSampleSettings = s; importer.SaveAndReimport();
                clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GetAssetPath(clip));
            }
            clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            clip.GetData(data, 0);
            var mono = new float[clip.samples];
            for (int i = 0; i < clip.samples; i++) { float sum = 0; for (int c = 0; c < clip.channels; c++) sum += data[i * clip.channels + c]; mono[i] = sum / clip.channels; }
            return mono;
        }

        // ───────── 無線電處理 ─────────

        // 真實對講機音效（使用者 2026-11-09 指定）：
        //   靜電底噪：Freesound #810922 newlocknew「COMTran_Walkie Talkie.Open Channel Static」CC BY 4.0（需在作品中標示作者）
        //   放開按鍵：Freesound #760245 LukaCafuka「Walkie-talkie end of transmission」CC0
        const string RadioFX = "Assets/MR2FLY/Gameplay/Audio/Boundary/RadioFX";
        const string StaticFile = RadioFX + "/WalkieStatic_newlocknew_810922_CCBY.mp3";
        const string SquelchFile = RadioFX + "/WalkieEnd_LukaCafuka_760245_CC0.wav";
        const float StaticFrom = 7.0f, StaticTo = 13.4f;   // 原檔第二段：穩定的開放頻道靜電（其他段落有嗶聲與爆音）
        const float StaticLevel = .028f;                    // 講話時底噪的 RMS（「些許的雜訊」）
        static float[] staticBed, squelch;

        static float[] Radio(float[] dry)
        {
            if (staticBed == null || squelch == null)
            {
                var s = AssetDatabase.LoadAssetAtPath<AudioClip>(StaticFile);
                var q = AssetDatabase.LoadAssetAtPath<AudioClip>(SquelchFile);
                if (s == null || q == null) throw new InvalidOperationException($"找不到對講機音效：{StaticFile}、{SquelchFile}");
                var full = Resample(ClipSamples(s), s.frequency, Rate);
                int a = (int)(StaticFrom * Rate), b = Mathf.Min(full.Length, (int)(StaticTo * Rate));
                staticBed = new float[b - a]; Array.Copy(full, a, staticBed, 0, staticBed.Length);
                float rms = Mathf.Sqrt(staticBed.Average(v => v * v));
                for (int i = 0; i < staticBed.Length; i++) staticBed[i] *= StaticLevel / Mathf.Max(1e-5f, rms);
                squelch = Resample(ClipSamples(q), q.frequency, Rate);
            }
            // 結構：按下通話（放鍵音開頭的喀聲）→ 0.15 秒開頻靜電 → 人聲＋靜電底噪 → 放開按鍵的「嚓」
            int click = (int)(.07f * Rate), lead = (int)(.15f * Rate), pad = (int)(.05f * Rate);
            int start = click + lead, end = start + dry.Length;
            var x = new float[end + squelch.Length + pad];
            // 人聲：頻寬限制（高通 380Hz、低通 3000Hz 各兩級）＋輕微失真（對講機喇叭推太大聲）
            var voice = (float[])dry.Clone();
            Normalize(voice, .9f);
            voice = Biquad(Biquad(voice, 380, false), 380, false);
            voice = Biquad(Biquad(voice, 3000, true), 3000, true);
            for (int i = 0; i < voice.Length; i++) voice[i] = (float)Math.Tanh(voice[i] * 2.6) / (float)Math.Tanh(2.6);
            Normalize(voice, .85f);
            Array.Copy(voice, 0, x, start, voice.Length);
            // 靜電底噪：從按下通話到放開，循環時 0.2 秒交叉淡化；開頻那 0.15 秒稍大聲
            int fade = (int)(.2f * Rate), period = staticBed.Length - fade, offset = random.Next(0, period);
            for (int i = click; i < end + (int)(.05f * Rate) && i < x.Length; i++)
            {
                int k = i - click + offset;
                int pos = k % period, cycle = k / period;
                float v = staticBed[pos];
                if (pos < fade && cycle > 0) { float t = pos / (float)fade; v = v * t + staticBed[pos + period] * (1 - t); }
                float gain = i < start ? Mathf.Lerp(1.8f, 1f, (i - click) / (float)lead) : 1f;
                if (i > end) gain *= 1 - (i - end) / (.05f * Rate);
                x[i] += v * gain;
            }
            // 開頭：放鍵音最前面的「喀」；結尾：完整的放開按鍵聲
            for (int i = 0; i < click && i < squelch.Length; i++) x[i] += squelch[i] * .8f * (1 - Mathf.Clamp01((i - click * .7f) / (click * .3f)));
            for (int i = 0; i < squelch.Length; i++) x[end + i] += squelch[i];
            Normalize(x, .92f);
            return x;
        }

        /// <summary>二階 Butterworth 濾波（RBJ）。</summary>
        static float[] Biquad(float[] x, float freq, bool lowpass)
        {
            double w0 = 2 * Math.PI * freq / Rate, alpha = Math.Sin(w0) / (2 * Math.Sqrt(.5)), cos = Math.Cos(w0);
            double b0, b1, b2, a0 = 1 + alpha, a1 = -2 * cos, a2 = 1 - alpha;
            if (lowpass) { b0 = (1 - cos) / 2; b1 = 1 - cos; b2 = (1 - cos) / 2; }
            else { b0 = (1 + cos) / 2; b1 = -(1 + cos); b2 = (1 + cos) / 2; }
            var y = new float[x.Length]; double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double v = (b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0;
                x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = (float)v;
            }
            return y;
        }

        // ───────── 合成音效 ─────────

        /// <summary>飛彈鎖定警告：急促的高頻嗶聲（每 0.14 秒一聲）。</summary>
        static float[] MissileWarning()
        {
            int n = (int)(1.12f * Rate); var x = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, phase = t % .14f;
                float env = Mathf.Clamp01(phase / .004f) * Mathf.Clamp01((.075f - phase) / .006f);
                x[i] = (float)(Math.Sin(2 * Math.PI * 1560 * t) + .25 * Math.Sin(2 * Math.PI * 3120 * t)) * env * .5f;
            }
            return x;
        }

        /// <summary>飛彈火箭引擎：低頻轟鳴＋嘶聲＋燃燒爆裂聲，前後交叉淡化成可無縫循環。</summary>
        static float[] Motor()
        {
            int n = 3 * Rate, fade = (int)(.4f * Rate); var raw = new float[n + fade];
            for (int i = 0; i < raw.Length; i++) raw[i] = (float)(random.NextDouble() * 2 - 1);
            var rumble = Biquad(Biquad(raw, 180, true), 180, true);
            var hiss = Biquad(Biquad(raw, 1800, false), 7000, true);
            var mix = new float[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float flutter = 1 + .18f * Mathf.PerlinNoise(t * 9f, 1.7f);
                mix[i] = rumble[i] * 3.2f * flutter + hiss[i] * .5f;
                if (random.NextDouble() < .004) mix[i] += (float)(random.NextDouble() * 2 - 1) * .6f;
            }
            Normalize(mix, .85f);
            var x = new float[n];
            for (int i = 0; i < n; i++) x[i] = mix[i];
            for (int i = 0; i < fade; i++) { float k = i / (float)fade; x[i] = mix[i] * k + mix[n + i] * (1 - k); }
            return x;
        }

        // 無人機受擊音效放在 Resources：受擊回饋元件是執行時建立的，用 Resources 載入
        public const string DroneHitOutput = "Assets/MR2FLY/Gameplay/Audio/Resources/MR2FLY/DroneHit";

        /// <summary>
        /// 無人機受擊：子彈擊中瞬間的脆響（寬頻爆破）→ 複合材質機殼的不諧和共鳴（數個快速衰減的分音）→
        /// 外殼碎裂的沙沙聲 → 鬆脫零件的細碎彈跳聲；第 4 種另加電路短路的劈啪聲。每種音高與分音稍有不同。
        /// </summary>
        static float[] DroneHit(int variant)
        {
            var rng = new System.Random(900 + variant * 37);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int n = (int)(.42f * Rate); var x = new float[n];
            float[] partials = { 610, 1370, 2240, 3480, 5150 };
            float detune = R(.88f, 1.15f);
            var noise = new float[n];
            for (int i = 0; i < n; i++) noise[i] = (float)(rng.NextDouble() * 2 - 1);
            var crunch = Biquad(Biquad(noise, 1800, false), 7500, true);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float crack = noise[i] * Mathf.Exp(-t * 900f) * 1.1f;                       // 撞擊瞬間
                float body = 0;
                for (int p = 0; p < partials.Length; p++)
                    body += Mathf.Sin(2 * Mathf.PI * partials[p] * detune * (1 + p * .013f * variant) * t) * Mathf.Exp(-t * (38f + p * 22f)) / (1 + p * .7f);
                float thump = Mathf.Sin(2 * Mathf.PI * R(80, 80) * t + 4f * Mathf.Exp(-t * 60)) * Mathf.Exp(-t * 26f) * .7f;
                float shards = crunch[i] * Mathf.Exp(-t * 55f) * .55f;
                x[i] = crack + body * .55f + thump + shards;
            }
            // 鬆脫零件、碎片彈跳：3～5 個細小的喀聲
            int clicks = 3 + rng.Next(3);
            for (int c = 0; c < clicks; c++)
            {
                int at = (int)(R(.05f, .3f) * Rate); float f = R(2500, 5200), amp = R(.08f, .22f);
                for (int i = 0; i < (int)(.012f * Rate) && at + i < n; i++) x[at + i] += Mathf.Sin(2 * Mathf.PI * f * i / Rate) * Mathf.Exp(-i / (float)Rate * 400f) * amp;
            }
            if (variant == 3)   // 電路短路
                for (int i = (int)(.02f * Rate); i < (int)(.16f * Rate); i++)
                {
                    float t = i / (float)Rate;
                    if (rng.NextDouble() < .35) x[i] += Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 117 * t)) * .16f * Mathf.Exp(-(t - .02f) * 18f) * (float)rng.NextDouble();
                }
            for (int i = 0; i < n; i++) x[i] = (float)Math.Tanh(x[i] * 1.6f);
            int fade = (int)(.04f * Rate);
            for (int i = 0; i < fade; i++) x[n - 1 - i] *= i / (float)fade;
            Normalize(x, .9f);
            return x;
        }

        // ───────── WAV ─────────

        static float[] ReadWav(string path, out int rate)
        {
            var b = File.ReadAllBytes(path);
            int channels = 1, bits = 16; rate = 16000; int pos = 12;
            float[] result = null;
            while (pos + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, pos, 4); int size = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { channels = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
                else if (id == "data")
                {
                    if (bits != 16) throw new InvalidDataException("只支援 16-bit PCM：" + path);
                    int frames = size / 2 / channels; result = new float[frames];
                    for (int f = 0; f < frames; f++) { float sum = 0; for (int c = 0; c < channels; c++) sum += BitConverter.ToInt16(b, pos + 8 + (f * channels + c) * 2) / 32768f; result[f] = sum / channels; }
                }
                pos += 8 + size + (size & 1);
            }
            return result ?? throw new InvalidDataException("找不到音訊資料：" + path);
        }

        static float[] Resample(float[] x, int from, int to)
        {
            if (from == to) return x;
            int n = (int)((long)x.Length * to / from); var y = new float[n];
            for (int i = 0; i < n; i++) { double p = i * (double)from / to; int a = (int)p; float t = (float)(p - a); y[i] = Mathf.Lerp(x[Math.Min(a, x.Length - 1)], x[Math.Min(a + 1, x.Length - 1)], t); }
            return y;
        }

        static void Normalize(float[] x, float peak)
        {
            float max = x.Max(v => Math.Abs(v));
            if (max > 1e-5f) for (int i = 0; i < x.Length; i++) x[i] *= peak / max;
        }

        static void WriteWav(string path, float[] x)
        {
            using var w = new BinaryWriter(File.Create(path));
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + x.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(x.Length * 2);
            foreach (float v in x) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
#endif
