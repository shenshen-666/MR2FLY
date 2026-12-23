using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 部署完成後、進入飛行前的開場過場：依配樂長度安排鏡頭，展示地形全景與各營人員執勤，
    /// 最後拉升成戰場全景並打出遊戲標題，淡黑後交回任務。鏡頭依場景實際 NPC／坦克位置即時產生，
    /// 營地擺設或人員調整後不需重新設定。空白鍵／Esc 跳過。
    /// </summary>
    public sealed class MR2FLYIntroCinematic : MonoBehaviour
    {
        /// <summary>配樂原始剪輯長度；鏡頭時間以此為基準，換配樂時會依新長度等比例縮放。</summary>
        private const float DesignLength = 32.27f;
        private const float TitleIn = 26.9f, FadeOutStart = 31.2f;
        private const float OpeningTitleIn = .5f, OpeningTitleOut = 4.8f;   // 開頭標題（在第一個全景鏡頭內）
        private const float MusicFadeIn = 3f;                                 // 配樂淡入秒數

        private struct Shot
        {
            public float start, end, fov;
            public string caption;
            /// <summary>切到此鏡頭時才呼叫：依當下人物／坦克位置選位，回傳 0~1 進度的鏡頭路徑。</summary>
            public Func<Func<float, Pose>> prepare;
        }
        private struct Pose { public Vector3 pos, look; public Pose(Vector3 p, Vector3 l) { pos = p; look = l; } }

        private sealed class CampInfo
        {
            public int index; public string name; public Vector3 center;
            public readonly List<MR2FLYNpcDutyAgent> people = new List<MR2FLYNpcDutyAgent>();
        }

        private MR2FLYBattlefieldMission mission;
        private Camera cam;
        private Terrain terrain;
        private AudioClip music;
        private float volume;
        private string[] titleLines;
        private int accentIndex = -1;   // 主標中以琥珀色強調的字母位置（-1 不強調）
        private Font displayFont, bodyFont;

        private readonly List<CampInfo> camps = new List<CampInfo>();
        private readonly List<Shot> shots = new List<Shot>();
        private GameObject overlay;
        private Image fade, topBar, bottomBar;
        private Text caption;
        private RectTransform titleRoot;
        private CanvasGroup titleGroup;
        private RectTransform titleBlock;
        private Text titleKicker, titleTag;
        private Image[] titleTagRules;
        private Volume grade;
        private VolumeProfile gradeProfile;
        private ColorAdjustments gradeColor;
        private FilmGrain gradeGrain;
        private AudioSource source;
        private bool skip;

        // 攝影機在 LateUpdate 擺位：人物動畫與坦克移動都更新完才讀它們的位置，主體不會晚一幀而抖動
        private bool driving, camSnap;
        private Func<float, Pose> camPath;
        private float camU, camT, camFov;
        private Vector3 smoothPos, smoothLook, posVel, lookVel;

        private void LateUpdate()
        {
            if (!driving || camPath == null) return;
            var pose = camPath(camU);
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            if (camSnap)
            {
                smoothPos = pose.pos; smoothLook = pose.look; posVel = lookVel = Vector3.zero; camSnap = false;
            }
            else
            {
                // 輕度平滑：吸收跟拍目標走路的細碎晃動，不影響鏡頭本身的運鏡
                smoothPos = Vector3.SmoothDamp(smoothPos, pose.pos, ref posVel, .18f, Mathf.Infinity, dt);
                smoothLook = Vector3.SmoothDamp(smoothLook, pose.look, ref lookVel, .28f, Mathf.Infinity, dt);
            }
            // 手持感：低頻微幅晃動（幅度減半）
            var shake = new Vector2(Mathf.PerlinNoise(camT * .3f, 1.3f) - .5f, Mathf.PerlinNoise(2.1f, camT * .3f) - .5f) * .25f;
            cam.fieldOfView = camFov;
            cam.transform.position = smoothPos;
            cam.transform.rotation = Quaternion.LookRotation(smoothLook - smoothPos) * Quaternion.Euler(shake.y, shake.x, 0);
        }

        public bool IsPlaying { get; private set; }

        public void Initialize(MR2FLYBattlefieldMission owner, Camera camera, Terrain field, AudioClip clip, float musicVolume,
                               string[] title, Font display, Font body, int titleAccent = -1)
        {
            mission = owner; cam = camera; terrain = field; music = clip; volume = musicVolume;
            titleLines = title; displayFont = display; bodyFont = body; accentIndex = titleAccent;
        }

        /// <summary>
        /// 播放過場。fadeFromScene = 目前畫面還看得到（部署畫面），先花 0.45 秒淡成黑再開始；
        /// onBlack 在畫面全黑時呼叫（收起部署介面）。finished 在結尾全黑時呼叫，之後本過場再由黑淡出。
        /// </summary>
        public IEnumerator Play(Action finished, Action onBlack = null, bool fadeFromScene = false)
        {
            IsPlaying = true; skip = false;
            float length = music != null ? music.length : DesignLength;
            float k = length / DesignLength;

            // 先蓋上黑幕，再做耗時的場景分析：卡頓發生在全黑期間，看不出來
            BuildOverlay();
            if (fadeFromScene)
            {
                fade.color = Color.clear;
                for (float s = 0; s < .45f; s += Step()) { fade.color = new Color(0, 0, 0, Smooth(s / .45f)); yield return null; }
                fade.color = Color.black;
            }
            onBlack?.Invoke();
            CollectCamps();
            CollectBlockers();
            BuildShots(k);
            BuildGrade();
            // 讓分析造成的長幀過去再開始計時與配樂，開頭的淡入才不會一下跳掉一大段
            yield return null;
            yield return null;

            cam.gameObject.SetActive(true);
            cam.enabled = true;
            float oldFov = cam.fieldOfView, oldFar = cam.farClipPlane;
            bool oldHdr = cam.allowHDR;
            cam.allowHDR = true;   // 過場的調色與曝光需要 HDR
            cam.farClipPlane = Mathf.Max(oldFar, 3000f);
            var camData = cam.GetComponent<UniversalAdditionalCameraData>();
            bool oldPost = camData != null && camData.renderPostProcessing;
            if (camData != null) camData.renderPostProcessing = true;
            var listener = cam.GetComponent<AudioListener>();
            if (listener == null) listener = cam.gameObject.AddComponent<AudioListener>();
            listener.enabled = true;

            source = overlay.AddComponent<AudioSource>();
            source.clip = music; source.volume = 0; source.spatialBlend = 0; source.playOnAwake = false;
            source.ignoreListenerPause = true;   // 過場期間遊戲世界靜音，只播配樂
            if (music != null) source.Play();

            int current = -1;
            Func<float, Pose> path = null;
            float t = 0;
            driving = true;
            while (t < length && !skip)
            {
                // 用每幀時間平順前進；音訊時鐘是一段一段跳的，只拿來緩慢校正，避免鏡頭一頓一頓
                t += Step();
                // 以配樂本身的播放位置校正（不用 AudioSettings.dspTime：過場期間 AudioListener.pause 會讓 dspTime 停住，
                // 時間軸會一直被拉回開頭，畫面在黑幕與第一個鏡頭間反覆閃爍）
                if (music != null && source.isPlaying)
                {
                    float audioT = source.time;
                    if (Mathf.Abs(audioT - t) > .15f) t = audioT;            // 卡頓過久才直接對齊
                    else t += (audioT - t) * Mathf.Min(1f, Time.unscaledDeltaTime * 2f);
                }
                int index = shots.FindIndex(s => t >= s.start && t < s.end);
                if (index < 0) index = shots.Count - 1;
                var shot = shots[index];
                if (index != current)
                {
                    current = index;
                    caption.text = "";
                    path = shot.prepare();
                    ShowCaption(activeCaption ?? shot.caption);
                    activeCaption = null;
                    camSnap = true;          // 切鏡頭時直接到位，不做平滑
                }
                camPath = path; camU = Mathf.InverseLerp(shot.start, shot.end, t); camT = t; camFov = shot.fov;

                // 配樂與畫面一起從黑淡入（前 3 秒）
                source.volume = mission.IntroMusicVolume * Smooth(Mathf.Clamp01(t / (MusicFadeIn * k)));
                // 曝光與顆粒每幀讀取任務上的設定，播放中在 Inspector 調整會立即生效
                gradeColor.postExposure.value = mission.IntroExposure;
                gradeGrain.intensity.value = mission.IntroGrain;
                UpdateOverlay(t, k);
                if (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame)) skip = true;
                if (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame)) skip = true;   // 手把 A／Menu 跳過
                yield return null;
            }

            if (skip)
            {
                // 跳過：0.4 秒淡黑並收音樂；標題在黑幕之上，要跟著一起變暗淡出，不能停在畫面上
                float from = fade.color.a, v0 = source.volume, title0 = titleGroup.alpha, caption0 = caption.color.a;
                for (float s = 0; s < .4f; s += Step())
                {
                    float u = s / .4f;
                    fade.color = new Color(0, 0, 0, Mathf.Lerp(from, 1, u));
                    source.volume = Mathf.Lerp(v0, 0, u);
                    titleGroup.alpha = Mathf.Lerp(title0, 0, Smooth(u));
                    var c = caption.color; c.a = Mathf.Lerp(caption0, 0, u); caption.color = c;
                    yield return null;
                }
                titleGroup.alpha = 0;
            }
            fade.color = Color.black;
            driving = false;

            cam.fieldOfView = oldFov; cam.farClipPlane = oldFar; cam.allowHDR = oldHdr;
            if (camData != null) camData.renderPostProcessing = oldPost;
            if (grade != null) Destroy(grade.gameObject);
            if (gradeProfile != null) Destroy(gradeProfile);
            IsPlaying = false;
            finished?.Invoke();

            // 交回任務（銜接鏡頭已在下層就位）後，等一幀讓交接的耗時過去，再由黑畫面淡入
            Destroy(caption.gameObject); Destroy(titleRoot.gameObject); Destroy(topBar.gameObject); Destroy(bottomBar.gameObject);
            yield return null;
            for (float s = 0; s < .8f; s += Step())
            {
                fade.color = new Color(0, 0, 0, 1 - Smooth(s / .8f));
                yield return null;
            }
            Destroy(overlay);
        }

        // ───────────────────────── 場景分析 ─────────────────────────

        private void CollectCamps()
        {
            camps.Clear();
            var map = new Dictionary<int, CampInfo>();
            foreach (var npc in mission.Roster)
            {
                if (npc == null || npc == mission.Target || npc.IsDead || npc.Camp < 0) continue;   // 任務編組（沒有營地）不算營地人員
                if (!map.TryGetValue(npc.Camp, out var c)) map[npc.Camp] = c = new CampInfo { index = npc.Camp };
                c.people.Add(npc);
            }
            foreach (var c in map.Values)
            {
                foreach (var p in c.people) c.center += p.transform.position;
                c.center /= c.people.Count;
                camps.Add(c);
            }
            // 依位置命名（與部署地圖的四個地名一致）
            Vector3 mid = terrain.transform.position + terrain.terrainData.size * .5f;
            var pool = new List<CampInfo>(camps);
            Name(c => c.center.z, "北部哨站", true);
            Name(c => c.center.x, "東部觀測區", true);
            Name(c => c.center.z, "南部入口", false);
            foreach (var c in pool) c.name = "補給營地";
            camps.Sort((a, b) => b.people.Count.CompareTo(a.people.Count));

            void Name(Func<CampInfo, float> key, string name, bool max)
            {
                if (pool.Count == 0) return;
                var best = pool[0];
                foreach (var c in pool) if (max ? key(c) > key(best) : key(c) < key(best)) best = c;
                best.name = name; pool.Remove(best);
            }
        }

        private CampInfo Camp(int rank) => camps.Count == 0 ? null : camps[Mathf.Clamp(rank, 0, camps.Count - 1) % camps.Count];
        private CampInfo CampNamed(string name) { foreach (var c in camps) if (c.name == name) return c; return Camp(0); }

        private MR2FLYNpcDutyAgent Pick(CampInfo camp, NpcDuty duty, MR2FLYNpcDutyAgent avoid = null)
        {
            if (camp == null) return null;
            MR2FLYNpcDutyAgent fallback = null;
            foreach (var p in camp.people)
            {
                if (p == avoid) continue;
                if (p.Duty == duty) return p;
                if (fallback == null) fallback = p;
            }
            return fallback;
        }

        private float Ground(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;
        private Vector3 Above(Vector3 p, float clearance) { p.y = Mathf.Max(p.y, Ground(p) + clearance); return p; }

        private static bool Clear(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; float len = d.magnitude;
            if (len < .5f) return true;
            foreach (var hit in Physics.SphereCastAll(from, .25f, d / len, len - .8f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>() != null || hit.collider.attachedRigidbody != null) continue;
                // 戰車本身的碰撞箱包住了瞄準點，不忽略的話戰車鏡頭永遠判定「被擋住」而被備案空拍取代
                if (hit.collider.GetComponentInParent<MR2FLYVehiclePatrol>() != null) continue;
                return false;
            }
            return true;
        }

        // ───────────────────────── 自動選位 ─────────────────────────
        // 很多營地擺件沒有碰撞體，所以除了物理檢查，也用所有模型的外框當作遮擋物。

        private readonly List<Bounds> blockers = new List<Bounds>();
        private Vector3 sunToward = Vector3.up;
        private string activeCaption;

        private void CollectBlockers()
        {
            blockers.Clear();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (b.size.y < .6f || b.size.magnitude > 60f) continue;          // 地面貼片、大型地形岩體不算
                if (r.GetComponentInParent<MR2FLYNpcDutyAgent>() != null || r.GetComponentInParent<MR2FLYVehiclePatrol>() != null) continue;
                blockers.Add(b);
            }
            var sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
            sunToward = sun != null ? -sun.transform.forward : Vector3.up;
        }

        private List<Bounds> Near(Vector3 p, float radius)
        {
            var list = new List<Bounds>();
            foreach (var b in blockers) if ((b.ClosestPoint(p) - p).sqrMagnitude < radius * radius) list.Add(b);
            return list;
        }

        /// <summary>從機位看得到目標點：沒有碰撞體或模型外框擋在中間。</summary>
        private bool Sees(Vector3 eye, Vector3 target, List<Bounds> near)
        {
            if (!Clear(eye, target)) return false;
            Vector3 d = eye - target; float len = d.magnitude;
            if (len < .5f) return true;
            var ray = new Ray(target, d / len);
            foreach (var b in near)
            {
                if (b.Contains(target)) continue;   // 主體所在的物件（例如站在棚下）不算遮擋
                if (b.IntersectRay(ray, out float hit) && hit > .3f && hit < len - .2f) return false;
            }
            return true;
        }

        /// <summary>機位本身不在地面下、不卡在任何模型或碰撞體裡。</summary>
        private bool Free(Vector3 eye, List<Bounds> near)
        {
            if (eye.y < Ground(eye) + .6f) return false;
            foreach (var b in near) { var e = b; e.Expand(1.2f); if (e.Contains(eye)) return false; }
            foreach (var c in Physics.OverlapSphere(eye, .6f, ~0, QueryTriggerInteraction.Ignore))
                if (!(c is TerrainCollider) && c.GetComponentInParent<MR2FLYNpcDutyAgent>() == null) return false;
            return true;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.zero; }
        private static Vector3 Dir(float degrees) => new Vector3(Mathf.Sin(degrees * Mathf.Deg2Rad), 0, Mathf.Cos(degrees * Mathf.Deg2Rad));

        /// <summary>
        /// 繞主體找機位：每 15° × 各距離 × 各高度，起點、中點、終點都必須看得到主體且機位不卡物件。
        /// 分數偏好順光（攝影機站在太陽那一側，主體受光面朝鏡頭）與拍到主體正面。
        /// 回傳的路徑會跟著主體移動，並在鏡頭期間緩慢繞行 sweep 度。
        /// 每個機位加上隨機分數、繞行方向也隨機，所以每次播放挑到的角度都不同（仍只在合格機位中挑）。
        /// </summary>
        private Func<float, Pose> Orbit(Func<Vector3> focus, Vector3 facing, float[] dists, float[] heights, float sweep, out float score)
        {
            Vector3 f0 = focus();
            float reach = 0; foreach (var d in dists) reach = Mathf.Max(reach, d);
            var near = Near(f0, reach + 12f);
            Vector3 sunH = Flat(sunToward), faceH = Flat(facing);
            score = float.MinValue; float bestAz = 0, bestD = dists[0], bestH = heights[0];
            if (UnityEngine.Random.value < .5f) sweep = -sweep;
            for (int a = 0; a < 24; a++)
                for (int di = 0; di < dists.Length; di++)
                    foreach (float h in heights)
                    {
                        float az = a * 15f, d = dists[di];
                        int good = 0;
                        for (int s = 0; s < 3; s++)
                        {
                            Vector3 eye = f0 + Dir(az + sweep * (s * .5f - .5f)) * d + Vector3.up * h;
                            if (Free(eye, near) && Sees(eye, f0, near)) good++;
                        }
                        Vector3 dir = Dir(az);
                        float sc = (good - 3) * 100f + 1.6f * Vector3.Dot(dir, sunH) + .8f * Vector3.Dot(dir, faceH) - .15f * di + UnityEngine.Random.Range(0f, 1.4f);
                        if (sc > score) { score = sc; bestAz = az; bestD = d; bestH = h; }
                    }
            return u =>
            {
                Vector3 f = focus();
                Vector3 eye = f + Dir(bestAz + sweep * (u - .5f)) * bestD + Vector3.up * bestH;
                return new Pose(Above(eye, .8f), f);
            };
        }

        private CampInfo CampOf(MR2FLYNpcDutyAgent npc) { foreach (var c in camps) if (c.people.Contains(npc)) return c; return null; }

        // ───────────────────────── 鏡頭表 ─────────────────────────

        private void BuildShots(float k)
        {
            shots.Clear();
            Vector3 size = terrain.terrainData.size;
            Vector3 mid = terrain.transform.position + new Vector3(size.x * .5f, 0, size.z * .5f);
            mid.y = Ground(mid);
            float span = Mathf.Max(size.x, size.z);
            var main = Camp(0);
            var second = Camp(1);
            var north = CampNamed("北部哨站");
            var east = CampNamed("東部觀測區");
            var south = CampNamed("南部入口");
            var supply = CampNamed("補給營地");

            // 每次播放隨機的全景方位與繞行方向
            float openYaw = UnityEngine.Random.Range(-40f, 40f), orbitStart = UnityEngine.Random.Range(0f, 360f);
            float orbitDir = UnityEngine.Random.value < .5f ? 1f : -1f, endYaw = UnityEngine.Random.Range(-35f, 35f);

            // 1. 0.0–5.0 破曉全景：高空緩慢推進
            Add(0f, 5f, 50f, "", u =>
            {
                Vector3 dir = (main != null ? main.center - mid : Vector3.forward); dir.y = 0; dir = dir.sqrMagnitude > 1 ? dir.normalized : Vector3.forward;
                dir = Quaternion.Euler(0, openYaw, 0) * dir;
                Vector3 p = mid - dir * span * .55f + Vector3.up * span * .2f + dir * span * .12f * u;
                return new Pose(Above(p, 60), Vector3.Lerp(mid, main != null ? main.center : mid, .5f));
            });

            // 2. 5.0–8.6 主營環繞：中空俯瞰營區秩序
            if (main != null) Add(5f, 8.6f, 42f, main.name + "　｜　集結完畢", u =>
            {
                float a = (orbitStart + orbitDir * Mathf.Lerp(-18, 18, u)) * Mathf.Deg2Rad;
                Vector3 p = main.center + new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a)) * 70f + Vector3.up * 42f;
                return new Pose(Above(p, 25), main.center);
            });

            // 3. 8.6–11.6 哨兵中景：從各營衛兵中挑「看得清楚、順光」的一位，望遠壓縮、緩慢繞行
            AddDynamic(8.6f, 11.6f, 30f, () =>
            {
                Func<float, Pose> best = null; float bestScore = float.MinValue; MR2FLYNpcDutyAgent chosen = null;
                foreach (var c in camps)
                    foreach (var p in c.people)
                    {
                        if (p.Duty != NpcDuty.Guard) continue;
                        var tr = p.transform;
                        var path = Orbit(() => tr.position + Vector3.up * 1.3f, tr.forward, new[] { 9f, 12f }, new[] { .7f, 1.4f }, 10f, out float sc);
                        if (c == north) sc += .3f;
                        sc += UnityEngine.Random.Range(0f, 1.5f);   // 每次挑不同的衛兵
                        if (sc > bestScore) { bestScore = sc; best = path; chosen = p; }
                    }
                if (best == null) return Aerial(main ?? north, 55f, 35f);
                activeCaption = (CampOf(chosen)?.name ?? "前線") + "　｜　警戒";
                return best;
            });

            // 4. 11.6–13.6 東部稜線：吊臂下降看河谷
            if (east != null) Add(11.6f, 13.6f, 46f, east.name + "　｜　監視河谷", u =>
            {
                Vector3 outward = east.center - mid; outward.y = 0; outward = outward.normalized;
                Vector3 p = east.center + outward * 40f + Vector3.up * Mathf.Lerp(38f, 18f, Smooth(u));
                return new Pose(Above(p, 8), Vector3.Lerp(east.center, mid, .35f));
            });

            // 5. 13.6–16.3 指揮者背影：越肩看向遠方主營（參考畫面的軍官剪影）
            if (main != null) AddDynamic(13.6f, 16.3f, 36f, () =>
            {
                // 候選：主營以外的人，越肩方向朝主營；機位不能卡物件、前方 15m 視線要通
                Func<float, Pose> best = null; float bestScore = float.MinValue;
                foreach (var c in camps)
                {
                    if (c == main) continue;
                    foreach (var p in c.people)
                    {
                        var tr = p.transform;
                        Vector3 toward = Flat(main.center - tr.position);
                        if (toward == Vector3.zero) continue;
                        Vector3 head = tr.position + Vector3.up * 1.7f, side = Vector3.Cross(Vector3.up, toward);
                        Vector3 eye = head - toward * 1.8f + side * .5f + Vector3.up * .2f;
                        var near = Near(head, 25f);
                        if (!Free(eye, near) || !Sees(eye, head + toward * 15f, near)) continue;
                        // 越肩背影本來就是剪影，偏好逆光；站得越高（視野越開闊）越好
                        float sc = -Vector3.Dot(toward, Flat(sunToward)) * .3f + (tr.position.y - main.center.y) * .05f + UnityEngine.Random.Range(0f, .8f);
                        if (sc <= bestScore) continue;
                        bestScore = sc;
                        best = u =>
                        {
                            Vector3 tw = Flat(main.center - tr.position), hd = tr.position + Vector3.up * 1.7f, sd = Vector3.Cross(Vector3.up, tw);
                            Vector3 e = hd - tw * Mathf.Lerp(2.0f, 1.6f, u) + sd * .5f + Vector3.up * .2f;
                            return new Pose(e, hd + tw * 60f - Vector3.up * 5f);
                        };
                    }
                }
                return best ?? Aerial(main, 45f, 30f);
            });

            // 6. 16.3–19.2 裝甲：中距離（40～55m、高 7～11m）固定機位，坦克朝鏡頭斜前方駛來，
            //    畫面同時帶到前方道路與周邊地形，看得出戰車在哪裡、正往哪裡巡邏
            var tanks = System.Array.FindAll(FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None), p => p.enabled);   // 只拍有在巡邏的坦克
            if (tanks.Length > 0) AddDynamic(16.3f, 19.2f, 44f, () =>
            {
                Vector3 bestEye = Vector3.zero; Transform bestTank = null; float bestScore = float.MinValue;
                foreach (var patrol in tanks)
                {
                    var tank = patrol.transform;
                    Vector3 f0 = tank.position + Vector3.up * 1.6f, fwd = Flat(tank.forward);
                    if (fwd == Vector3.zero) continue;
                    var near = Near(f0, 65f);
                    float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                    for (int a = -7; a <= 7; a++)
                        foreach (float d in new[] { 40f, 48f, 55f })
                            foreach (float h in new[] { 7f, 11f })
                            {
                                Vector3 eye = f0 + Dir(yaw + a * 10f) * d + Vector3.up * h;
                                eye.y = Mathf.Max(eye.y, Ground(eye) + 2.5f);
                                if (!Free(eye, near) || !Sees(eye, f0, near) || !Sees(eye, f0 + fwd * 15f, near)) continue;
                                float sc = 1.6f * Vector3.Dot(Dir(yaw + a * 10f), Flat(sunToward)) - Mathf.Abs(Mathf.Abs(a) - 4) * .1f + UnityEngine.Random.Range(0f, 1.2f);
                                if (sc > bestScore) { bestScore = sc; bestEye = eye; bestTank = tank; }
                            }
                }
                if (bestTank == null) return Aerial(main, 50f, 30f);
                CampInfo nearest = null;
                foreach (var c in camps)
                    if (nearest == null || (c.center - bestTank.position).sqrMagnitude < (nearest.center - bestTank.position).sqrMagnitude) nearest = c;
                activeCaption = nearest != null && (nearest.center - bestTank.position).magnitude < 150f ? "裝甲巡邏　｜　" + nearest.name : "裝甲巡邏";
                Vector3 fixedEye = bestEye; Transform t = bestTank;
                // 瞄準點放在戰車前方：構圖留出它要開往的道路
                return u => new Pose(fixedEye, t.position + t.forward * 8f + Vector3.up * 1.2f);
            });

            // 7. 19.2–22.4 人群：主營內人最密集的一群，中景緩慢繞行
            if (main != null) AddDynamic(19.2f, 22.4f, 34f, () =>
            {
                var group = RandomDenseGroup(main, 12f);
                Vector3 facing = Vector3.zero; foreach (var p in group) facing += p.transform.forward;
                var path = Orbit(() => GroupCenter(group) + Vector3.up * 1.2f, facing, new[] { 16f, 21f, 27f }, new[] { 2.5f, 4.5f }, 16f, out _);
                activeCaption = main.name + "　｜　執勤";
                return path;
            });

            // 8. 22.4–25.4 南部入口：閘口中遠景緩慢繞行
            if (south != null) AddDynamic(22.4f, 25.4f, 38f, () =>
            {
                activeCaption = south.name + "　｜　封鎖線";
                return Orbit(() => south.center + Vector3.up * 1.5f, Vector3.zero, new[] { 30f, 38f }, new[] { 7f, 11f }, 8f, out _);
            });

            // 9. 25.4–結尾 拉升全景：由主營上空一路升高後退，打出標題
            Add(25.4f, DesignLength + 1f, 48f, "", u =>
            {
                Vector3 focus = main != null ? main.center : mid;
                Vector3 back = focus - mid; back.y = 0; back = back.sqrMagnitude > 1 ? back.normalized : Vector3.back;
                back = Quaternion.Euler(0, endYaw, 0) * back;
                float e = Smooth(u);
                Vector3 p = focus + back * Mathf.Lerp(25f, span * .32f, e) + Vector3.up * Mathf.Lerp(18f, span * .22f, e);
                return new Pose(Above(p, 15), Vector3.Lerp(focus, mid, e * .7f));
            });

            // 依實際配樂長度縮放
            for (int i = 0; i < shots.Count; i++)
            {
                var s = shots[i]; s.start *= k; s.end *= k; shots[i] = s;
            }
            // 缺鏡頭時把前一個鏡頭延長補位
            for (int i = 1; i < shots.Count; i++)
            {
                var prev = shots[i - 1]; prev.end = shots[i].start; shots[i - 1] = prev;
            }
            if (shots.Count > 0) { var first = shots[0]; first.start = 0; shots[0] = first; }

            void Add(float a, float b, float fov, string text, Func<float, Pose> pose) =>
                shots.Add(new Shot { start = a, end = b, fov = fov, caption = text, prepare = () => pose });
            void AddDynamic(float a, float b, float fov, Func<Func<float, Pose>> prepare) =>
                shots.Add(new Shot { start = a, end = b, fov = fov, caption = "", prepare = prepare });
        }

        /// <summary>選位失敗時的備案：營地上空斜俯瞰。</summary>
        private Func<float, Pose> Aerial(CampInfo camp, float distance, float height)
        {
            Vector3 c = camp != null ? camp.center : terrain.transform.position + terrain.terrainData.size * .5f;
            Vector3 dir = Flat(sunToward); if (dir == Vector3.zero) dir = Vector3.back;
            return u => new Pose(Above(c + Quaternion.Euler(0, Mathf.Lerp(-8, 8, u), 0) * dir * distance + Vector3.up * height, 20f), c);
        }

        /// <summary>從人數達最多那群七成以上的人群中隨機挑一群。</summary>
        private static List<MR2FLYNpcDutyAgent> RandomDenseGroup(CampInfo camp, float radius)
        {
            var groups = new List<List<MR2FLYNpcDutyAgent>>(); int most = 0;
            foreach (var a in camp.people)
            {
                var g = new List<MR2FLYNpcDutyAgent>();
                foreach (var b in camp.people)
                    if ((a.transform.position - b.transform.position).sqrMagnitude < radius * radius) g.Add(b);
                groups.Add(g); most = Mathf.Max(most, g.Count);
            }
            groups.RemoveAll(g => g.Count < Mathf.Max(2, most * .7f));
            return groups.Count > 0 ? groups[UnityEngine.Random.Range(0, groups.Count)] : DensestGroup(camp, radius);
        }

        private static List<MR2FLYNpcDutyAgent> DensestGroup(CampInfo camp, float radius)
        {
            var best = new List<MR2FLYNpcDutyAgent>();
            foreach (var a in camp.people)
            {
                var group = new List<MR2FLYNpcDutyAgent>();
                foreach (var b in camp.people)
                    if ((a.transform.position - b.transform.position).sqrMagnitude < radius * radius) group.Add(b);
                if (group.Count > best.Count) best = group;
            }
            return best;
        }

        private static Vector3 GroupCenter(List<MR2FLYNpcDutyAgent> group)
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var p in group) if (p != null) { sum += p.transform.position; n++; }
            return n > 0 ? sum / n : Vector3.zero;
        }

        private static float Smooth(float u) => u * u * (3 - 2 * u);
        // 單幀最多前進 1/30 秒：卡頓的那一幀不會讓淡入淡出或鏡頭一下跳很多
        private static float Step() => Mathf.Min(Time.unscaledDeltaTime, 1 / 30f);

        // ───────────────────────── 調色 ─────────────────────────

        private void BuildGrade()
        {
            gradeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            var color = gradeColor = gradeProfile.Add<ColorAdjustments>(true);
            color.saturation.Override(-22f);
            color.contrast.Override(12f);
            color.postExposure.Override(mission.IntroExposure);
            color.colorFilter.Override(new Color(.94f, .97f, 1f));
            var vignette = gradeProfile.Add<Vignette>(true);
            vignette.intensity.Override(.28f); vignette.smoothness.Override(.5f);
            var grain = gradeGrain = gradeProfile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Medium3); grain.intensity.Override(mission.IntroGrain);
            var split = gradeProfile.Add<SplitToning>(true);
            split.shadows.Override(new Color(.42f, .5f, .56f)); split.highlights.Override(new Color(.6f, .55f, .47f)); split.balance.Override(25f);
            var go = new GameObject("Intro Cinematic Grade");
            grade = go.AddComponent<Volume>();
            grade.isGlobal = true; grade.priority = 100; grade.profile = gradeProfile;
        }

        // ───────────────────────── 畫面字卡 ─────────────────────────

        private void BuildOverlay()
        {
            overlay = new GameObject("Intro Cinematic Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 60;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            topBar = Bar(true); bottomBar = Bar(false);
            // VR：電影黑邊在空間面板上只會變成兩條擋住視野的黑塊，不顯示（子物件「跳過提示」照常顯示）
            topBar.enabled = bottomBar.enabled = !MR2FLYVR.Active;

            caption = MakeText("Caption", overlay.transform, bodyFont, 26, TextAnchor.MiddleLeft, new Color(.88f, .87f, .82f, 0));
            var cr = caption.rectTransform; cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0, 0);
            cr.anchoredPosition = new Vector2(96, 150); cr.sizeDelta = new Vector2(900, 44);

            var hint = MakeText("Skip Hint", overlay.transform, bodyFont, 22, TextAnchor.MiddleRight, new Color(.8f, .8f, .78f, .55f));
            hint.text = "SPACE 跳過";
            var hr = hint.rectTransform; hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(1, 0);
            hr.anchoredPosition = new Vector2(-60, 38); hr.sizeDelta = new Vector2(500, 40);
            hint.transform.SetParent(bottomBar.transform, true);

            BuildTitle();

            fade = new GameObject("Fade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fade.transform.SetParent(overlay.transform, false);
            Stretch(fade.rectTransform); fade.color = Color.black; fade.raycastTarget = false;
            MR2FLYVR.RegisterFade(fade);   // VR：黑幕要遮住整個視野，不是只蓋住面板
            titleRoot.SetAsLastSibling();   // 標題蓋在黑畫面之上：開頭在黑底浮現、結尾在黑底停留後淡出

            Image Bar(bool top)
            {
                var bar = new GameObject(top ? "Letterbox Top" : "Letterbox Bottom", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                bar.transform.SetParent(overlay.transform, false);
                var r = bar.rectTransform;
                r.anchorMin = new Vector2(0, top ? 1 : 0); r.anchorMax = new Vector2(1, top ? 1 : 0); r.pivot = new Vector2(.5f, top ? 1 : 0);
                r.sizeDelta = new Vector2(0, 0); bar.color = Color.black; bar.raycastTarget = false;
                return bar;
            }
        }

        private const float TitleSize = 290f;          // 主標字級（模板字為窄體，字級放大）
        private static readonly Color TitleInk = new Color(.93f, .92f, .88f);
        private static readonly Color TitleAmber = new Color(.886f, .635f, .231f);

        /// <summary>
        /// 標題（整組水平、垂直置中）：
        ///   上方超寬細小字「O P E R A T I O N」
        ///   主標「ROTOR」軍用模板字，指定位置的字母為琥珀色
        ///   副標「──── W A R F A R E ────」等寬小字、兩側細線
        /// 主標每個字母各自一個 Text，依實際字形外框（不是行框）排列，字距與置中才準確。
        /// </summary>
        private void BuildTitle()
        {
            titleRoot = new GameObject("Title", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            titleRoot.SetParent(overlay.transform, false);
            titleRoot.anchorMin = titleRoot.anchorMax = titleRoot.pivot = new Vector2(.5f, .5f);
            titleRoot.sizeDelta = new Vector2(1600, 600);
            titleGroup = titleRoot.GetComponent<CanvasGroup>(); titleGroup.alpha = 0;

            string kicker = titleLines.Length > 0 ? titleLines[0] : "";
            string main = (titleLines.Length > 1 ? titleLines[1] : "ROTOR").ToUpperInvariant();
            string tag = (titleLines.Length > 2 ? titleLines[2] : "WARFARE").ToUpperInvariant();

            titleBlock = new GameObject("Title Block", typeof(RectTransform)).GetComponent<RectTransform>();
            titleBlock.SetParent(titleRoot, false);
            titleBlock.anchorMin = titleBlock.anchorMax = titleBlock.pivot = new Vector2(.5f, .5f);
            titleBlock.sizeDelta = Vector2.zero;

            // 主標：字身中線放在 y=0，整行以字形外框寬度置中
            var line = BuildLine(main, out float halfHeight);
            float width = Width(line);
            foreach (var g in line) g.text.rectTransform.anchoredPosition += new Vector2(-width * .5f, 0);

            // 上方小字
            float kickerY = halfHeight + 62f;
            titleKicker = MakeText("Title Kicker", titleRoot, MR2FLYFonts.DisplayLight, 38, TextAnchor.MiddleCenter, TitleInk);
            titleKicker.text = Spaced(kicker, "  ");
            CenterText(titleKicker, kickerY);

            // 副標：等寬小字＋兩側細線（線長約主標寬的一成五）
            float tagY = -halfHeight - 72f;
            titleTag = MakeText("Title Tag", titleRoot, MR2FLYFonts.Mono, 46, TextAnchor.MiddleCenter, TitleInk);
            titleTag.text = Spaced(tag, "  ");
            CenterText(titleTag, tagY);
            float tagHalf = titleTag.preferredWidth * .5f, rule = Mathf.Max(120f, width * .16f), gap = 40f;
            titleTagRules = new Image[2];
            for (int side = 0; side < 2; side++)
            {
                var img = new GameObject(side == 0 ? "Tag Rule Left" : "Tag Rule Right", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                img.transform.SetParent(titleRoot, false); img.raycastTarget = false; img.color = new Color(TitleInk.r, TitleInk.g, TitleInk.b, .75f);
                var r = img.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
                r.pivot = new Vector2(side == 0 ? 1 : 0, .5f);
                r.sizeDelta = new Vector2(rule, 2);
                r.anchoredPosition = new Vector2((side == 0 ? -1 : 1) * (tagHalf + gap), tagY);
                titleTagRules[side] = img;
            }

            // 整組上下置中：上緣為小字、下緣為副標
            float top = kickerY + 26f, bottom = tagY - 30f;
            titleRoot.anchoredPosition = new Vector2(0, -(top + bottom) * .5f);
        }

        private static string Spaced(string s, string pad) =>
            string.IsNullOrEmpty(s) ? "" : string.Join(pad, s.ToCharArray().Select(c => c.ToString()));

        private static void CenterText(Text t, float y)
        {
            var r = t.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.sizeDelta = new Vector2(1600, 60); r.anchoredPosition = new Vector2(0, y);
        }

        private struct Glyph { public Text text; public float width; }

        private List<Glyph> BuildLine(string word, out float halfHeight)
        {
            var list = new List<Glyph>();
            float x = 0, tracking = TitleSize * .045f;
            halfHeight = TitleSize * .35f;
            for (int i = 0; i < word.Length; i++)
            {
                char ch = word[i];
                if (ch == ' ') { x += TitleSize * .3f; continue; }
                var t = MakeText("Glyph " + ch, titleBlock, displayFont, Mathf.RoundToInt(TitleSize), TextAnchor.MiddleLeft, i == accentIndex ? TitleAmber : TitleInk);
                t.text = ch.ToString();
                var r = t.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.pivot = new Vector2(0, .5f);
                r.sizeDelta = new Vector2(TitleSize * 1.4f, TitleSize * 1.6f);
                GlyphBounds(t, out float left, out float right, out float centerLocal, out float half);
                if (i == 0) halfHeight = half;
                // 字形外框對齊：左緣貼齊 x、字身中心貼齊 y=0
                r.anchoredPosition = new Vector2(x - left, -centerLocal);
                float w = right - left;
                list.Add(new Glyph { text = t, width = w });
                x += w + tracking;
            }
            return list;
        }

        private static float Width(List<Glyph> line)
        {
            if (line.Count == 0) return 0;
            var last = line[line.Count - 1];
            GlyphBounds(last.text, out float left, out _, out _, out _);
            return last.text.rectTransform.anchoredPosition.x + left + last.width;
        }

        /// <summary>以 TextGenerator 取得字形在 Text 本地座標的左右緣、垂直中心與半高（相對於樞紐）。</summary>
        private static void GlyphBounds(Text t, out float left, out float right, out float centerY, out float halfHeight)
        {
            var settings = t.GetGenerationSettings(t.rectTransform.rect.size);
            var gen = new TextGenerator();
            gen.Populate(t.text, settings);
            float ppu = Mathf.Max(settings.scaleFactor, .0001f);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var v in gen.verts)
            {
                minX = Mathf.Min(minX, v.position.x); maxX = Mathf.Max(maxX, v.position.x);
                minY = Mathf.Min(minY, v.position.y); maxY = Mathf.Max(maxY, v.position.y);
            }
            if (gen.vertexCount == 0) { left = 0; right = t.fontSize * .7f; centerY = 0; halfHeight = t.fontSize * .35f; return; }
            // 頂點座標已經以樞紐（左緣中點）為原點
            left = minX / ppu; right = maxX / ppu;
            centerY = (minY + maxY) * .5f / ppu;
            halfHeight = (maxY - minY) * .5f / ppu;
        }

        private void UpdateOverlay(float t, float k)
        {
            // 開頭 2.5 秒淡入、結尾淡黑
            float fadeIn = 1 - Mathf.Clamp01(t / (2.5f * k));
            float fadeOut = Mathf.Clamp01((t - FadeOutStart * k) / ((DesignLength - FadeOutStart) * k));
            fade.color = new Color(0, 0, 0, Mathf.Max(fadeIn, fadeOut));

            // 2.39:1 電影黑邊於前 1.5 秒滑入
            float bar = Mathf.Lerp(0, 1, Smooth(Mathf.Clamp01(t / (1.5f * k)))) * 128f;
            topBar.rectTransform.sizeDelta = new Vector2(0, bar); bottomBar.rectTransform.sizeDelta = new Vector2(0, bar);

            // 標題：主標由放大收斂並輕微閃爍（像探照燈掃過）；上方小字稍後淡入；副標細線由內往外展開
            // 開頭：黑畫面上浮現標題、背景淡入後收掉；結尾：拉升全景時再出現，最後隨黑畫面一起淡出
            bool opening = t < OpeningTitleOut * k + .1f;
            float tt = opening ? t - OpeningTitleIn * k : t - TitleIn * k;
            float outFade = opening
                ? 1 - Mathf.Clamp01((t - (OpeningTitleOut - .7f) * k) / (.7f * k))
                : 1 - Mathf.Clamp01((t - (DesignLength - .5f) * k) / (.5f * k));
            if (tt <= 0) titleGroup.alpha = 0;
            else
            {
                float a = Smooth(Mathf.Clamp01(tt / 1.4f)) * outFade;
                titleGroup.alpha = a * (1 - .1f * Mathf.PerlinNoise(tt * 7f, .5f));
                float s = Mathf.Lerp(1.12f, 1f, Smooth(Mathf.Clamp01(tt / 3.5f)));
                titleBlock.localScale = new Vector3(s, s, 1);
                var c = titleKicker.color; c.a = Smooth(Mathf.Clamp01((tt - .6f) / 1f)); titleKicker.color = c;
                c = titleTag.color; c.a = Smooth(Mathf.Clamp01((tt - 1.1f) / 1f)); titleTag.color = c;
                float grow = Smooth(Mathf.Clamp01((tt - 1.1f) / 1.2f));
                foreach (var rule in titleTagRules) rule.rectTransform.localScale = new Vector3(grow, 1, 1);
            }

            // 地名字卡：出現 0.5 秒淡入、停留、鏡頭結束前淡出
            if (captionFull.Length > 0)
            {
                captionAge += Time.unscaledDeltaTime;
                var c = caption.color; c.a = Mathf.Clamp01(captionAge / .5f) * (tt > 0 ? 0 : 1); caption.color = c;
                int shown = Mathf.Min(caption.text.Length, Mathf.FloorToInt(captionAge * 24));
                caption.text = captionFull.Substring(0, shown);
            }
        }

        private float captionAge;
        private string captionFull = "";

        private void ShowCaption(string text)
        {
            captionFull = text ?? ""; captionAge = 0;
            caption.text = "";
        }

        private static Text MakeText(string name, Transform parent, Font font, int size, TextAnchor anchor, Color color)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.font = font; text.fontSize = size; text.alignment = anchor; text.color = color; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
    }
}
