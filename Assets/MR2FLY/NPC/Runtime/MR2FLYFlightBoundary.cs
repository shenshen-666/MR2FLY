using UnityEngine;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 作戰區飛行範圍：無人機接近地圖邊界時，指揮所以無線電呼叫並在畫面顯示警告與返回倒數；
    /// 時限內回到作戰區即解除；仍繼續往外飛（倒數歸零或越過最遠界線）就判定違反軍令，
    /// 從作戰區內遠處發射一枚防空飛彈追擊擊毀無人機，任務失敗並播放攔截回放。
    /// 飛彈飛行途中無人機若已回到地圖邊界內，飛彈中止並在空中自毀，指揮所嚴厲告誡；之後再越界不再警告、直接擊落。
    /// </summary>
    public sealed class MR2FLYFlightBoundary : MonoBehaviour
    {
        [Header("作戰區範圍")]
        [Tooltip("離地圖邊界多少公尺內開始警告（往內量）。0＝飛出戰場地圖邊界才警告（與部署畫面的戰場地圖同大）。")]
        [Min(0f)] [SerializeField] private float warningMargin = 0f;
        [Tooltip("回到離邊界多少公尺以上才解除警告；比警告距離大，避免在邊緣反覆觸發。")]
        [Min(10f)] [SerializeField] private float safeMargin = 30f;
        [Tooltip("超出地圖邊界多少公尺立刻發射飛彈，不等倒數。")]
        [Min(0f)] [SerializeField] private float hardLimit = 150f;
        [Tooltip("開始警告後必須返回的秒數；歸零仍未返回即發射飛彈。")]
        [Min(3f)] [SerializeField] private float returnSeconds = 12f;
        [Tooltip("飛彈已發射後，無人機回到地圖邊界內多少公尺即中止攻擊：飛彈轉向偏離並在空中自毀，指揮所再次嚴厲告誡。")]
        [Min(0f)] [SerializeField] private float divertMargin = 20f;
        [Tooltip("飛彈中止後最晚幾秒自毀（通常繞到玩家後方就會先自毀）。")]
        [Min(.5f)] [SerializeField] private float divertSelfDestructSeconds = 7f;
        [Tooltip("飛彈中止過一次後，再越出地圖邊界是否不再警告、直接發射飛彈（指揮所告誡時已說明）。")]
        [SerializeField] private bool noSecondWarning = true;

        [Header("飛彈")]
        [Tooltip("防空飛彈 Prefab（需有 MR2FLYBoundaryMissile）。")]
        [SerializeField] private MR2FLYBoundaryMissile missilePrefab;
        [Tooltip("發射點與無人機的水平距離（公尺）：從作戰區內側遠處飛來；不要超過無人機攝影機可視距離 1000m。")]
        [Min(100f)] [SerializeField] private float launchDistance = 880f;
        [Tooltip("發射點比無人機高多少公尺。")]
        [SerializeField] private float launchHeight = 160f;
        [Tooltip("空中爆炸特效。")]
        [SerializeField] private GameObject airburstPrefab;
        [Tooltip("空中爆炸後的殘煙特效。")]
        [SerializeField] private GameObject airburstSmokePrefab;
        [Tooltip("空中爆炸特效尺寸倍率。")]
        [Min(.1f)] [SerializeField] private float airburstScale = 2.2f;

        [Header("無線電與音效")]
        [Tooltip("第一次警告：接近作戰區邊界。")]
        [SerializeField] private AudioClip radioWarning;
        [Tooltip("第二次警告：已離開作戰區域。")]
        [SerializeField] private AudioClip radioWarningAgain;
        [Tooltip("最後警告：再不返回以違抗軍令論處。")]
        [SerializeField] private AudioClip radioFinal;
        [Tooltip("下令擊落。")]
        [SerializeField] private AudioClip radioLaunch;
        [Tooltip("已返回作戰區域。")]
        [SerializeField] private AudioClip radioReturn;
        [Tooltip("飛彈已發射、無人機及時返回：飛彈中止並自毀，嚴厲告誡擅離作戰區的嚴重性。")]
        [SerializeField] private AudioClip radioDiverted;
        [Tooltip("邊界警報聲（循環）；空白＝不播（使用者覺得像救護車，已移除）。")]
        [SerializeField] private AudioClip alarmLoop;
        [Tooltip("飛彈鎖定警告聲（循環）。")]
        [SerializeField] private AudioClip missileWarningLoop;
        [Tooltip("飛彈命中爆炸聲；之後可換成真實錄音素材。")]
        [SerializeField] private AudioClip explosionClip;
        [Tooltip("無線電語音音量。")] [Range(0, 1)] [SerializeField] private float radioVolume = .55f;
        [Tooltip("飛彈鎖定警告嗶聲音量（邊界警報聲預設不使用）。")] [Range(0, 1)] [SerializeField] private float alarmVolume = .16f;
        [Tooltip("飛彈命中爆炸聲音量。")] [Range(0, 1)] [SerializeField] private float explosionVolume = .7f;

        // 字幕格式：第一行英文、第二行中文；用「|」分段，第 n 段英文與第 n 段中文同時顯示，依英文字數比例在語音長度內依序切換
        [Header("字幕（以 | 分段，依序顯示）")]
        [Tooltip("第一次警告字幕。第一行英文、第二行中文，用 | 分段；各段依序顯示，避免一行太長超出畫面。")]
        [SerializeField] private string subtitleWarning = "渡鴉一號，你正在接近作戰區邊界，|立即掉頭返回！";
        [Tooltip("第二次警告字幕。格式同上：英文一行、中文一行，用 | 分段。")]
        [SerializeField] private string subtitleWarningAgain = "渡鴉一號，你已離開作戰區域！|重複，立即返回，這是命令！";
        [Tooltip("最後警告字幕。格式同上。")]
        [SerializeField] private string subtitleFinal = "最後警告！|再不返回，以違抗軍令論處！";
        [Tooltip("下令擊落字幕。格式同上。")]
        [SerializeField] private string subtitleLaunch = "渡鴉一號違抗軍令。|防空單位，准許擊落。";
        [Tooltip("返回作戰區字幕。格式同上。")]
        [SerializeField] private string subtitleReturn = "收到，渡鴉一號已返回作戰區域，|繼續執行任務。";
        [Tooltip("飛彈中止告誡字幕。格式同上。")]
        [SerializeField] private string subtitleDiverted = "飛彈已中止。|再擅離作戰區一次，|不會再有任何警告，直接擊落！";
        [Tooltip("每段字幕至少顯示幾秒。")]
        [Min(.5f)] [SerializeField] private float minSegmentSeconds = 1.6f;

        private enum Phase { Clear, Warning, Inbound, Done }
        private Phase phase = Phase.Clear;
        private MR2FLYBattlefieldMission mission;
        private Rect area;
        private float timeLeft, subtitleUntil;
        private bool warnedAgain, warnedFinal, onNotice;
        private AudioSource radio, alarm;
        private MR2FLYBoundaryMissile missile;

        private GameObject hud;
        private Text subtitle;

        public bool IsWarning => phase == Phase.Warning;
        public bool MissileInbound => phase == Phase.Inbound;
        public float TimeLeft => timeLeft;
        public float SafeMargin => safeMargin;
        public AudioClip ExplosionClip => explosionClip;
        public float ExplosionVolume => explosionVolume;

        /// <summary>任務開始飛行時呼叫：記下地形範圍、建立警告畫面與音源。</summary>
        public void Begin(MR2FLYBattlefieldMission owner, Terrain terrain, RectTransform flightRoot, Font font)
        {
            mission = owner;
            SetArea(terrain);
            phase = Phase.Clear;
            warnedAgain = warnedFinal = onNotice = false;
            if (radio == null) radio = NewSource("Boundary Radio");
            if (alarm == null) { alarm = NewSource("Boundary Alarm"); alarm.loop = true; }
            if (hud == null) BuildHud(flightRoot, font);
            ShowHud(false);
        }

        /// <summary>作戰區＝主地形範圍。</summary>
        public void SetArea(Terrain terrain)
        {
            var o = terrain.transform.position; var s = terrain.terrainData.size;
            area = new Rect(o.x, o.z, s.x, s.z);
        }

        /// <summary>無人機離作戰區邊界的水平距離（公尺）：區內為正，越界為負。</summary>
        public float EdgeDistance(Vector3 p) => Mathf.Min(p.x - area.xMin, area.xMax - p.x, p.z - area.yMin, area.yMax - p.z);

        private void Update()
        {
            if (mission == null) return;
            if (!mission.IsActive)
            {
                if (phase != Phase.Done) Stop();
                return;
            }
            if (subtitle != null && subtitle.gameObject.activeSelf)
            {
                AdvanceSubtitle();
                if (Time.time > subtitleUntil && !radio.isPlaying) subtitle.gameObject.SetActive(false);
            }
            var drone = mission.Drone;
            if (drone == null || !drone.gameObject.activeInHierarchy) return;
            float edge = EdgeDistance(drone.transform.position);
            switch (phase)
            {
                case Phase.Clear:
                    // 已被告誡過：不再警告，一越出地圖邊界就直接發射
                    if (onNotice && noSecondWarning) { if (edge < 0) LaunchMissile(); }
                    else if (edge < warningMargin) BeginWarning();
                    break;
                case Phase.Warning:
                    timeLeft -= Time.deltaTime;
                    if (edge > safeMargin) { Returned(); break; }
                    if (!warnedAgain && (edge < warningMargin - hardLimit * .4f || timeLeft < returnSeconds * .55f)) { warnedAgain = true; Say(radioWarningAgain, subtitleWarningAgain); }
                    if (!warnedFinal && timeLeft < 4f) { warnedFinal = true; Say(radioFinal, subtitleFinal); }
                    if (timeLeft <= 0 || edge < -hardLimit) LaunchMissile();

                    break;
                case Phase.Inbound:
                    // 飛彈還在飛、無人機已回到邊界內：中止攻擊
                    if (missile != null && missile.IsFlying && edge > divertMargin) DivertMissile();
                    break;
            }
        }

        private void BeginWarning()
        {
            phase = Phase.Warning;
            timeLeft = returnSeconds;
            warnedAgain = warnedFinal = false;
            alarm.clip = alarmLoop; alarm.volume = alarmVolume;
            if (alarmLoop != null) alarm.Play();
            Say(radioWarning, subtitleWarning);
            ShowHud(true);
        }

        private void Returned()
        {
            phase = Phase.Clear;
            alarm.Stop();
            Say(radioReturn, subtitleReturn);
            ShowHud(false);
        }

        private void LaunchMissile()
        {
            phase = Phase.Inbound;
            Say(radioLaunch, subtitleLaunch);
            alarm.Stop();
            alarm.clip = missileWarningLoop; alarm.volume = alarmVolume * 1.2f;
            if (missileWarningLoop != null) alarm.Play();
            var drone = mission.Drone.transform;
            // 從作戰區內側遠處（地圖中心方向）發射：玩家往外逃時飛彈從後方追上
            Vector3 inward = new Vector3(area.center.x, 0, area.center.y) - new Vector3(drone.position.x, 0, drone.position.z);
            inward = inward.sqrMagnitude > 1 ? inward.normalized : -drone.forward;
            Vector3 start = drone.position + inward * launchDistance;
            start.y = drone.position.y + launchHeight;
            if (Physics.Raycast(start + Vector3.up * 500f, Vector3.down, out var ground, 2000f, ~0, QueryTriggerInteraction.Ignore))
                start.y = Mathf.Max(start.y, ground.point.y + 60f);
            if (missilePrefab == null) { Hit(drone.position); return; }
            missile = Instantiate(missilePrefab, start, Quaternion.LookRotation(drone.position - start));
            missile.name = "Boundary Missile";
            mission.Replay?.TrackMissile(missile.transform);
            missile.Launch(drone, Hit);
            ShowHud(true);
        }

        /// <summary>無人機及時返回：飛彈偏離並自毀、解除警告，指揮所再次告誡擅離作戰區的嚴重性。</summary>
        private void DivertMissile()
        {
            phase = Phase.Clear;
            onNotice = true;
            alarm.Stop();
            mission.Replay?.UntrackMissile();
            missile.Divert(point => SpawnAirburst(point, false), divertSelfDestructSeconds);
            missile = null;
            Say(radioDiverted, subtitleDiverted);
        }

        private void Hit(Vector3 point)
        {
            phase = Phase.Done;
            alarm.Stop();
            ShowHud(false);
            mission.ResolveBoundaryViolation(point, this);
        }

        /// <summary>任務結束（擊中目標、被擊落、違令）時收起警告與聲音；飛行中的飛彈直接移除。</summary>
        public void Stop()
        {
            phase = Phase.Done;
            if (alarm != null) alarm.Stop();
            ShowHud(false);
            if (missile != null) { missile.DetachSmoke(); Destroy(missile.gameObject); missile = null; }
        }

        // ───────── 回放與爆炸 ─────────

        /// <summary>回放用的飛彈外觀（沒有追蹤與引擎聲）。</summary>
        public GameObject CreateMissileVisual()
        {
            if (missilePrefab == null) return null;
            var copy = Instantiate(missilePrefab);
            copy.name = "Replay Missile";
            copy.UseAsReplayVisual();
            return copy.gameObject;
        }

        /// <summary>空中爆炸：火球＋殘煙；聲音由任務在撞擊瞬間播放。</summary>
        public void SpawnAirburst(Vector3 point) => SpawnAirburst(point, true);

        /// <summary>空中爆炸；debris＝是否噴出無人機碎片（飛彈自毀時沒有）。</summary>
        public void SpawnAirburst(Vector3 point, bool debris)
        {
            if (airburstPrefab != null)
            {
                var fx = Instantiate(airburstPrefab, point, Quaternion.identity);
                fx.transform.localScale *= airburstScale;
                Destroy(fx, 6f);
            }
            if (airburstSmokePrefab != null)
            {
                var smoke = Instantiate(airburstSmokePrefab, point, Quaternion.identity);
                smoke.transform.localScale *= airburstScale;
                Destroy(smoke, 12f);
            }
            PlayExplosion(point, debris);
            if (debris) SpawnDebris(point);
        }

        /// <summary>
        /// 爆炸聲。原本用 PlayClipAtPoint（3D、預設衰減從 1m 開始），回放攝影機在幾十公尺外時幾乎聽不到。
        /// 擊落無人機（回放命中瞬間）：2D 全音量；飛彈中止自毀（在玩家後方約百公尺）：半 3D、100m 內不衰減，聽得出方向也聽得清楚。
        /// </summary>
        private void PlayExplosion(Vector3 point, bool shotDown)
        {
            if (explosionClip == null) return;
            var go = new GameObject("Boundary Explosion Sound");
            go.transform.position = point;
            var source = go.AddComponent<AudioSource>();
            source.clip = explosionClip; source.volume = explosionVolume; source.playOnAwake = false; source.ignoreListenerPause = true;
            source.spatialBlend = shotDown ? 0f : .6f;
            source.minDistance = 100f; source.maxDistance = 3000f; source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.Play();
            Destroy(go, explosionClip.length + .2f);
        }

        /// <summary>無人機碎片：幾塊冒煙的小碎片往下墜落。</summary>
        private void SpawnDebris(Vector3 point)
        {
            var dark = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.12f, .12f, .11f) };
            for (int i = 0; i < 7; i++)
            {
                var piece = GameObject.CreatePrimitive(i % 3 == 0 ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                piece.name = "Drone Debris";
                piece.transform.position = point + Random.insideUnitSphere * .6f;
                piece.transform.localScale = new Vector3(Random.Range(.08f, .3f), Random.Range(.03f, .1f), Random.Range(.1f, .45f));
                piece.GetComponent<Renderer>().sharedMaterial = dark;
                var body = piece.AddComponent<Rigidbody>();
                body.mass = .3f;
                body.linearVelocity = Random.insideUnitSphere * 9f + Vector3.up * 3f;
                body.angularVelocity = Random.insideUnitSphere * 12f;
                Destroy(piece, 12f);
            }
        }

        // ───────── 無線電 ─────────

        private AudioSource NewSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.spatialBlend = 0; source.playOnAwake = false; source.ignoreListenerPause = true;
            return source;
        }

        private void Say(AudioClip clip, string text)
        {
            if (clip != null) { radio.Stop(); radio.clip = clip; radio.volume = radioVolume; radio.Play(); }
            if (subtitle == null) return;
            float total = clip != null ? clip.length : 4f;
            pages = Paginate(text, total, out pageEnds);
            pageIndex = -1;
            sayStart = Time.time;
            subtitleUntil = Time.time + Mathf.Max(total, pageEnds[pageEnds.Length - 1]);
            subtitle.gameObject.SetActive(true);
            AdvanceSubtitle();
        }

        private string[] pages;
        private float[] pageEnds;
        private int pageIndex;
        private float sayStart;

        /// <summary>依經過時間切換到對應的字幕段。</summary>
        private void AdvanceSubtitle()
        {
            if (pages == null || subtitle == null) return;
            float t = Time.time - sayStart;
            int i = 0; while (i < pages.Length - 1 && t >= pageEnds[i]) i++;
            if (i != pageIndex) { pageIndex = i; subtitle.text = pages[i]; }
        }

        /// <summary>
        /// 字幕分段：第一行英文、第二行中文，各自以「|」分段，第 n 段英文配第 n 段中文；
        /// 每段顯示時間依英文字數比例分配語音長度（至少 minSegmentSeconds 秒）。前綴「COMMAND:／指揮所：」每段都保留。
        /// </summary>
        private string[] Paginate(string text, float total, out float[] ends)
        {
            var lines = text.Split('\n');
            string Prefix(string s, out string body)
            {
                int k = s.IndexOf("COMMAND:", System.StringComparison.Ordinal) == 0 ? 8 : s.IndexOf("指揮所：", System.StringComparison.Ordinal) == 0 ? 4 : 0;
                body = s.Substring(k).Trim(); return s.Substring(0, k);
            }
            string enPrefix = Prefix(lines[0], out string en), zhPrefix = "", zh = "";
            if (lines.Length > 1) zhPrefix = Prefix(lines[1], out zh);
            var enParts = en.Split('|'); var zhParts = lines.Length > 1 ? zh.Split('|') : new string[0];
            int n = Mathf.Max(enParts.Length, zhParts.Length);
            var result = new string[n]; var weight = new float[n]; float sum = 0;
            for (int i = 0; i < n; i++)
            {
                string e = i < enParts.Length ? enParts[i].Trim() : "", z = i < zhParts.Length ? zhParts[i].Trim() : "";
                string first = e.Length > 0 ? (enPrefix.Length > 0 ? enPrefix + " " : "") + e : "";
                string second = z.Length > 0 ? zhPrefix + z : "";
                result[i] = first.Length > 0 && second.Length > 0 ? first + "\n" + second : first + second;
                weight[i] = Mathf.Max(1, e.Length > 0 ? e.Length : z.Length * 2); sum += weight[i];
            }
            ends = new float[n]; float acc = 0;
            for (int i = 0; i < n; i++) { acc += Mathf.Max(minSegmentSeconds, total * weight[i] / sum); ends[i] = acc; }
            return result;
        }

        // ───────── 警告畫面 ─────────

        private static readonly Color Red = new Color(.92f, .26f, .2f, 1);
        private static readonly Color Amber = new Color(.95f, .72f, .2f, 1);

        private void BuildHud(RectTransform root, Font font)
        {
            hud = new GameObject("Boundary Warning", typeof(RectTransform));
            var rect = (RectTransform)hud.transform;
            rect.SetParent(root, false); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            // 使用者要求：不出現紅色邊框，也不要中央警告面板與方向箭頭；只靠無線電語音與下方字幕告知玩家
            subtitle = Label(root, new Vector2(0, -385), new Vector2(1500, 90), 28, font, new Color(.93f, .95f, .9f, 1));
            subtitle.lineSpacing = 1.1f;
            subtitle.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
            subtitle.gameObject.SetActive(false);
        }

        private void ShowHud(bool on) { if (hud != null) hud.SetActive(on); }

        private static Text Label(Transform parent, Vector2 position, Vector2 size, int fontSize, Font font, Color color)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = font; label.fontSize = fontSize; label.color = color; label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow; label.verticalOverflow = VerticalWrapMode.Overflow;
            Place(label.rectTransform, position, size);
            return label;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
    }
}
