using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 任務車輛的程式合成音效（不需外部素材）：柴油引擎循環、車門開關、機槍點放、煞車洩氣、主砲、砲彈爆炸、殘骸零件撞擊。
    /// 每種聲音只合成一次並共用。
    /// </summary>
    public static class MR2FLYVehicleAudio
    {
        private const int Rate = 44100;
        private static AudioClip engine, tankEngine, door, machineGun, brake, horn, cannon, shellBurst, debris;

        /// <summary>柴油引擎怠速循環（1 秒，可無縫循環）；以 AudioSource.pitch 表現轉速。</summary>
        public static AudioClip Engine => engine ??= EngineLoop("Diesel Engine Loop", 36f, .35f, 1);
        /// <summary>坦克引擎的低沉循環。</summary>
        public static AudioClip TankEngine => tankEngine ??= EngineLoop("Tank Engine Loop", 24f, .55f, 2);
        public static AudioClip Door => door ??= DoorClunk();
        public static AudioClip MachineGun => machineGun ??= GunBurst();
        public static AudioClip Brake => brake ??= BrakeHiss();
        public static AudioClip Horn => horn ??= HornBlast();
        /// <summary>坦克主砲發射：砲口爆壓的低頻重擊＋高頻破裂聲＋迴響。</summary>
        public static AudioClip Cannon => cannon ??= CannonShot();
        /// <summary>砲彈近炸／落地爆炸。</summary>
        public static AudioClip ShellBurst => shellBurst ??= Burst();
        /// <summary>車輛被炸時零件四散的金屬撞擊聲。</summary>
        public static AudioClip Debris => debris ??= DebrisRattle();

        private static AudioClip CannonShot()
        {
            int length = (int)(Rate * 2.2f);
            var data = new float[length];
            var random = new System.Random(17);
            float low = 0;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float white = (float)random.NextDouble() * 2 - 1;
                low = Mathf.Lerp(low, white, .03f);
                float crack = white * Mathf.Exp(-t * 40) * 1.2f;
                float thump = Mathf.Sin(2 * Mathf.PI * (48 - 20 * t) * t) * Mathf.Exp(-t * 4) * 1.4f;
                float rumble = low * Mathf.Exp(-t * 1.6f) * 4f;
                data[i] = crack + thump + rumble;
            }
            return Make("Tank Cannon", data, 1f);
        }

        private static AudioClip Burst()
        {
            int length = (int)(Rate * 1.6f);
            var data = new float[length];
            var random = new System.Random(23);
            float low = 0;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float white = (float)random.NextDouble() * 2 - 1;
                low = Mathf.Lerp(low, white, .06f);
                data[i] = white * Mathf.Exp(-t * 25) + low * Mathf.Exp(-t * 2.5f) * 3f + Mathf.Sin(2 * Mathf.PI * 60 * t) * Mathf.Exp(-t * 6);
            }
            return Make("Shell Burst", data, .95f);
        }

        private static AudioClip DebrisRattle()
        {
            int length = (int)(Rate * 1.4f);
            var data = new float[length];
            var random = new System.Random(29);
            for (int k = 0; k < 14; k++)
            {
                int start = (int)(Mathf.Pow((float)random.NextDouble(), 1.6f) * length * .85f);
                float pitch = 300 + (float)random.NextDouble() * 1400, gain = .3f + (float)random.NextDouble() * .7f;
                for (int i = 0; start + i < length && i < Rate / 5; i++)
                {
                    float t = (float)i / Rate;
                    data[start + i] += (Mathf.Sin(2 * Mathf.PI * pitch * t) * .6f + ((float)random.NextDouble() * 2 - 1) * .5f) * Mathf.Exp(-t * 35) * gain;
                }
            }
            return Make("Wreck Debris", data, .8f);
        }

        private static AudioClip EngineLoop(string name, float firing, float rumble, int seed)
        {
            int length = Rate;          // 1 秒；所有頻率都是整數 Hz，首尾相接不會爆音
            var data = new float[length];
            var random = new System.Random(seed);
            float noise = 0, lowNoise = 0;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                // 點火脈衝：基頻與泛音，外加每轉一次的強弱起伏
                float pulse = Mathf.Sin(2 * Mathf.PI * firing * t) * .5f + Mathf.Sin(2 * Mathf.PI * firing * 2 * t) * .3f
                              + Mathf.Sin(2 * Mathf.PI * firing * 3 * t) * .15f + Mathf.Sin(2 * Mathf.PI * firing * 5 * t) * .06f;
                pulse *= .75f + .25f * Mathf.Sin(2 * Mathf.PI * (firing * .5f) * t);
                noise = Mathf.Lerp(noise, (float)random.NextDouble() * 2 - 1, .08f);
                lowNoise = Mathf.Lerp(lowNoise, noise, .05f);
                data[i] = pulse * .55f + lowNoise * rumble + noise * .08f;
            }
            // 首尾交叉淡化，讓雜訊也無縫
            int fade = Rate / 20;
            for (int i = 0; i < fade; i++)
            {
                float w = (float)i / fade;
                data[i] = data[i] * w + data[length - fade + i] * (1 - w);
            }
            var trimmed = new float[length - fade];
            System.Array.Copy(data, trimmed, trimmed.Length);
            return Make(name, trimmed, .6f);
        }

        private static AudioClip DoorClunk()
        {
            int length = (int)(Rate * .35f);
            var data = new float[length];
            var random = new System.Random(7);
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float thump = Mathf.Sin(2 * Mathf.PI * 70 * t) * Mathf.Exp(-t * 18);
                float latch = ((float)random.NextDouble() * 2 - 1) * Mathf.Exp(-t * 60) * .6f;
                float ring = Mathf.Sin(2 * Mathf.PI * 410 * t) * Mathf.Exp(-t * 25) * .2f;
                data[i] = thump + latch + ring;
            }
            return Make("Vehicle Door", data, .9f);
        }

        private static AudioClip GunBurst()
        {
            // 5 發點放，每發 0.09 秒
            int length = (int)(Rate * .5f);
            var data = new float[length];
            var random = new System.Random(11);
            for (int shot = 0; shot < 5; shot++)
            {
                int start = (int)(shot * .09f * Rate);
                for (int i = 0; start + i < length && i < Rate * .2f; i++)
                {
                    float t = (float)i / Rate;
                    float crack = ((float)random.NextDouble() * 2 - 1) * Mathf.Exp(-t * 55);
                    float boom = Mathf.Sin(2 * Mathf.PI * 90 * t) * Mathf.Exp(-t * 30) * .8f;
                    data[start + i] += crack + boom;
                }
            }
            return Make("Machine Gun Burst", data, .95f);
        }

        private static AudioClip BrakeHiss()
        {
            int length = (int)(Rate * .8f);
            var data = new float[length];
            var random = new System.Random(3);
            float smooth = 0;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float white = (float)random.NextDouble() * 2 - 1;
                smooth = Mathf.Lerp(smooth, white, .5f);
                data[i] = (white - smooth) * Mathf.Min(1, t * 30) * Mathf.Exp(-t * 3.5f);
            }
            return Make("Air Brake", data, .5f);
        }

        private static AudioClip HornBlast()
        {
            int length = (int)(Rate * .7f);
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Min(1, t * 40) * Mathf.Min(1, (.7f - t) * 20);
                float a = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 311 * t)) * .4f + Mathf.Sin(2 * Mathf.PI * 392 * t) * .5f;
                data[i] = a * env;
            }
            return Make("Truck Horn", data, .55f);
        }

        private static AudioClip Make(string name, float[] data, float peak)
        {
            float max = 0;
            foreach (float v in data) max = Mathf.Max(max, Mathf.Abs(v));
            if (max > 0) for (int i = 0; i < data.Length; i++) data[i] *= peak / max;
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>在世界位置播放一次 3D 音效。</summary>
        public static void PlayAt(AudioClip clip, Vector3 position, float volume, float maxDistance = 160f)
        {
            if (clip == null) return;
            var go = new GameObject(clip.name);
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip; source.volume = volume; source.spatialBlend = 1; source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 8; source.maxDistance = maxDistance; source.dopplerLevel = 0;
            source.Play();
            Object.Destroy(go, clip.length + .1f);
        }
    }
}
