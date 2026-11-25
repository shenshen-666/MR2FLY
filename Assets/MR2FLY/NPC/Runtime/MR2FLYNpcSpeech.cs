using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// NPC 對話字幕：聊天、示警、無線電通報等台詞，從本機情境台詞庫組出（含方位、距離、營地等變數）。
    /// 無人機飛行中且距離說話者在收音距離內時，才在畫面下方顯示「名字：台詞」中文字幕。
    /// 第一次有人說話時自動建立，不需放進場景。
    /// </summary>
    public sealed class MR2FLYNpcSpeech : MonoBehaviour
    {
        [Tooltip("無人機與說話者在這個距離（公尺）內才收得到對話。")]
        [Min(1f)] [SerializeField] private float hearDistance = 40f;
        [Tooltip("每句字幕停留的秒數。")]
        [Min(.5f)] [SerializeField] private float lineSeconds = 3.2f;
        [Tooltip("畫面上同時最多顯示幾句（新的在下面，舊的往上推）。")]
        [Range(1, 6)] [SerializeField] private int maxLines = 3;
        [Tooltip("字幕字級。")]
        [Range(16, 60)] [SerializeField] private int fontSize = 30;
        [Tooltip("字幕距離畫面底部的高度（像素）。")]
        [Min(0f)] [SerializeField] private float bottomMargin = 96f;

        private static MR2FLYNpcSpeech instance;
        private MR2FLYBattlefieldMission mission;
        private Text label;
        private readonly List<(string name, string text, float until, Object speaker)> lines = new();
        private static readonly Dictionary<Object, (int topic, int startTurn)> chats = new();

        /// <summary>一般說話：說話者在收音範圍內就顯示字幕。</summary>
        public static void Say(Transform speaker, string name, string text, float seconds = 0f)
        {
            if (speaker == null || string.IsNullOrEmpty(text)) return;
            var self = Instance();
            if (self == null || !self.CanHear(speaker.position)) return;
            foreach (var l in self.lines)
                if (l.speaker == speaker && l.text == text) return;   // 同一句還在畫面上就不重複
            self.lines.Add((name, text, Time.time + (seconds > 0 ? seconds : self.lineSeconds), speaker));
            while (self.lines.Count > self.maxLines) self.lines.RemoveAt(0);
            self.Refresh();
        }

        /// <summary>NPC 說話（自動取名字）。</summary>
        public static void Say(MR2FLYNpcDutyAgent npc, string text, float seconds = 0f)
        {
            if (npc != null && !npc.IsDead) Say(npc.transform, NameOf(npc), text, seconds);
        }

        /// <summary>聊天輪到自己說話：同一個聊天點同一段對話維持同一個話題，台詞依序往下接。</summary>
        public static void Chat(MR2FLYNpcDutyAgent npc, MR2FLYNpcDutyAgent partner, Object place, int turn)
        {
            if (npc == null || place == null) return;
            // 上一個話題聊完再停兩輪，就換新話題（像真人聊完一段停一下再開新話題）
            if (!chats.TryGetValue(place, out var talk) || turn - talk.startTurn > Topics[talk.topic].Length + 2 || turn < talk.startTurn)
                chats[place] = talk = (PickTopic(npc, partner), turn);
            var topic = Topics[talk.topic];
            int index = turn - talk.startTurn;
            if (index >= topic.Length) return;   // 話題聊完就安靜一下
            string line = topic[index];
            int bar = line.IndexOf('|');
            if (bar >= 0)
            {
                // 說了要去做什麼，就真的去做；自己做不到的（例如巡邏兵不負責搬貨、沒箱子可搬），改說自己現在最適合去做的事
                string said = line.Substring(0, bar);
                if (System.Enum.TryParse(line.Substring(bar + 1), out NpcActivity next))
                {
                    if (npc.Desire(next) <= .01f)
                    {
                        float best = .01f;
                        foreach (var option in new[] { NpcActivity.Rest, NpcActivity.Haul, NpcActivity.Guard, NpcActivity.Patrol, NpcActivity.Train, NpcActivity.Work })
                        {
                            float d = npc.Desire(option);
                            if (d > best) { best = d; next = option; }
                        }
                        if (best <= .01f) { Say(npc, "我等下再看看要做什麼。", 0f); return; }
                        var pool = StartLines(next);
                        said = pool[Random.Range(0, pool.Length)];
                    }
                    npc.Intend(next);
                }
                line = said;
            }
            Say(npc, line, 0f);
        }

        /// <summary>
        /// 挑話題：帶行動的話題依「說那句話的人」現在有多想做那件事加權（累了就聊休息、有貨沒搬就聊搬貨、哨位沒人就聊補位），
        /// 做不到的（例如沒箱子可搬）幾乎不會被挑到；閒聊話題固定權重。兩人輪流，偶數句是開口的人、奇數句是對方。
        /// </summary>
        private static int PickTopic(MR2FLYNpcDutyAgent opener, MR2FLYNpcDutyAgent partner)
        {
            var weights = new float[Topics.Length];
            float total = 0;
            for (int t = 0; t < Topics.Length; t++)
            {
                float w = 1f;
                for (int i = 0; i < Topics[t].Length; i++)
                {
                    int bar = Topics[t][i].IndexOf('|');
                    if (bar < 0 || !System.Enum.TryParse(Topics[t][i].Substring(bar + 1), out NpcActivity act)) continue;
                    var who = i % 2 == 0 || partner == null ? opener : partner;
                    w = .05f + 2.5f * Mathf.Clamp01(who.Desire(act));
                }
                weights[t] = w;
                total += w;
            }
            float pick = Random.value * total;
            for (int t = 0; t < Topics.Length; t++) { pick -= weights[t]; if (pick <= 0) return t; }
            return Topics.Length - 1;
        }

        /// <summary>開始一件事時的交代（不含聊天）。</summary>
        public static string[] StartLines(NpcActivity activity) => activity switch
        {
            NpcActivity.Haul => new[] { "我去搬貨。", "那邊還有箱子，我去拿。", "補給堆那邊我來處理。" },
            NpcActivity.Rest => new[] { "我先去休息一下。", "腳快斷了，去坐一下。", "我去喝口水。" },
            NpcActivity.Guard => new[] { "換我站哨了。", "我去哨位。", "交班時間到了。" },
            NpcActivity.Patrol => new[] { "我去外圍巡一圈。", "巡邏時間到了。", "我去看看外面。" },
            NpcActivity.Train => new[] { "去訓練場了。", "練一下，別生疏了。", "班長叫集合，我先過去。" },
            NpcActivity.Work => new[] { "我去工作台。", "東西還沒修好，我去弄一下。", "我去幫忙整理裝備。" },
            _ => new[] { "我去忙了。" },
        };
        public static readonly string[] PickUp = { "這箱我拿走了。", "好重……", "這箱要送到另一邊。" };
        public static readonly string[] Deliver = { "放好了，再去拿一箱。", "搞定，下一箱。", "這裡快堆滿了。" };
        public static readonly string[] RestArrive = { "總算能坐一下。", "累死了……", "休息五分鐘就好。" };

        // ───────────────────────── 情境台詞 ─────────────────────────

        public static string Line(string[] pool, Vector3 from, Vector3 threat, int camp = -1)
        {
            string line = pool[Random.Range(0, pool.Length)];
            Vector3 d = threat - from; d.y = 0;
            return line.Replace("{dir}", Direction(d)).Replace("{dist}", (Mathf.Round(d.magnitude / 5f) * 5f).ToString("0"))
                       .Replace("{camp}", camp >= 0 ? CampNames[camp % CampNames.Length] : "這裡");
        }

        public static readonly string[] SpotArmed = { "敵機！在{dir}邊！", "有無人機！{dir}方，大概{dist}公尺！", "上面有東西！注意{dir}邊！" };
        public static readonly string[] SpotUnarmed = { "快躲起來！有無人機！", "無人機！大家找掩護！", "{dir}邊有東西飛過來，快散開！" };
        public static readonly string[] RadioCall = { "{camp}呼叫指揮所，{dir}方發現無人機，距離約{dist}公尺，請求支援！", "這裡是{camp}，有無人機在{dir}邊盤旋，請派人過來！", "{camp}回報，敵方無人機，{dir}方{dist}公尺，重複，{dir}方{dist}公尺！" };
        public static readonly string[] SpotRepeat = { "它還在{dir}邊盤旋！", "還沒走，還在{dir}方！", "注意，它又飛回來了！", "別出去，它還在上面！" };
        public static readonly string[] SupportReply = { "收到，馬上過去。", "收到，正在前往。", "了解，帶槍過去支援。" };
        public static readonly string[] GotRifle = { "拿到槍了！", "槍到手，走！", "好了，我有槍了！" };
        public static readonly string[] NoRifle = { "槍架空了！", "沒槍了，先躲！", "槍都被拿走了！" };
        public static readonly string[] OpenFire = { "開火！打下它！", "瞄準！它在{dir}邊！", "壓制射擊，別讓它靠近！" };
        public static readonly string[] ArmorCall = { "打不下來，請求裝甲支援！", "需要坦克！座標{dir}方{dist}公尺！", "呼叫裝甲，步槍打不到它！" };
        public static readonly string[] Flee = { "快跑！別停下來！", "往後撤！離它遠一點！", "別待在空地上，走！" };
        public static readonly string[] Hide = { "躲這裡，別出聲。", "趴低，別讓它看到。", "先別動，等它飛走。" };
        public static readonly string[] Dodge = { "小心！", "趴下！", "它衝過來了！" };
        public static readonly string[] LookoutSpot = { "敵機來襲！{dir}方向！", "瞭望塔發現無人機，在{dir}邊！" };
        public static readonly string[] LookoutRadio = { "瞭望塔回報：{dir}方發現無人機，約{dist}公尺，已通知支援。", "塔台呼叫，敵機在{dir}方{dist}公尺，請各單位注意！" };
        public static readonly string[] LookoutSearching = { "瞭望塔收到地面示警，正在搜索目標。", "塔台回報，地面有人發現敵機，我這邊還在找。", "瞭望塔持續搜索中，請地面報告方位。" };
        public static readonly string[] LookoutRoutine = { "瞭望塔例行回報，各方向沒有異狀。", "塔台回報，視野良好，一切正常。", "這裡是瞭望塔，持續監視中，沒有動靜。" };

        private static readonly string[] CampNames = { "一號營", "二號營", "三號營", "四號營" };

        /// <summary>
        /// 聊天話題：兩人輪流，一句接一句。句尾「|活動」表示說這句的人接著要去做那件事（例如「|Haul」＝去搬貨），
        /// 說完就結束聊天並優先去做，讓說的話和行為一致；字幕不會顯示「|」後面的標記。
        /// </summary>
        private static readonly string[][] Topics =
        {
            new[] { "今天補給車又晚了。", "聽說橋那邊在檢查，排了很久。", "再不來，晚餐只剩罐頭了。", "罐頭總比沒有好。" },
            new[] { "你昨晚有睡嗎？", "睡不到三小時，換哨換到頭暈。", "那你快去躺一下吧。", "好，我先去休息。|Rest" },
            new[] { "最近天上常有怪聲音。", "你是說無人機？", "嗯，聽說北邊有人看到。", "那我去外圍繞一圈看看。|Patrol" },
            new[] { "這箱彈藥要搬去哪？", "先放到帳篷後面，等班長點收。", "好，我再去搬一箱。|Haul" },
            new[] { "家裡有來信嗎？", "上週收到一封，說一切都好。", "那就好，我好久沒收到了。", "會來的，郵車也常延誤。" },
            new[] { "班長今天心情不太好。", "因為車子又壞了吧。", "修車的說要等零件。", "我去工作台看看能不能先修。|Work" },
            new[] { "你槍保養了嗎？", "還沒，等下就去。", "記得槍機也要上油。", "知道啦，我現在就去。|Work" },
            new[] { "這裡的水好像不太乾淨。", "記得煮過再喝。", "濾水器又不夠用了。", "我去補給那邊搬新的過來。|Haul" },
            new[] { "聽說下週要調防。", "去哪？", "還不確定，可能是南邊入口。", "那邊更荒涼，連棵樹都沒有。" },
            new[] { "晚餐吃什麼？", "應該又是豆子湯。", "連吃三天了。", "有熱的就不錯了，我先去吃。|Rest" },
            new[] { "剛剛巡邏有看到什麼嗎？", "沒有，只有幾隻鳥。", "保持警覺，最近不太平靜。", "我再去巡一趟。|Patrol" },
            new[] { "你的靴子破了。", "對啊，補給說下批才有。", "先用膠帶纏一下吧。", "已經纏第三層了。" },
            new[] { "訓練場那邊在集合了。", "又要操練？", "班長說今天要練射擊。", "好吧，走，一起去。|Train" },
            new[] { "我累到不行了。", "去睡一下吧，我幫你看著。", "真的？那我先去躺一下。|Rest" },
            new[] { "補給堆那邊還有幾箱沒搬。", "順便把空箱收回來。", "知道了，我現在去搬。|Haul" },
            new[] { "哨位那邊好像沒人。", "帶好無線電再過去。", "放心，我去補位。|Guard" },
            new[] { "發電機又在怪叫了。", "大概又是皮帶鬆了。", "我去工作台拿工具修一下。|Work" },
            new[] { "外圍有人說看到腳印。", "小心點，帶上槍。", "我這就去繞一圈看看。|Patrol" },
        };

        private static readonly string[] Surnames =
        {
            "陳", "林", "黃", "張", "李", "王", "吳", "劉", "蔡", "楊", "許", "鄭", "謝", "郭", "洪", "曾", "周", "賴", "徐", "葉",
            "簡", "鍾", "莊", "邱", "蘇", "高", "朱", "何", "羅", "呂", "江", "沈", "彭", "游", "詹", "胡", "施", "余", "盧", "傅",
            "趙", "孫", "馬", "韓", "唐", "馮", "董", "程", "范", "石",
        };

        /// <summary>字幕上的名字：職務＋姓氏（依識別碼固定）。</summary>
        public static string NameOf(MR2FLYNpcDutyAgent npc)
        {
            string role = npc.Duty switch
            {
                NpcDuty.Guard => "哨兵",
                NpcDuty.Patrol => "巡邏兵",
                NpcDuty.Logistics => "補給兵",
                _ => "後勤兵",
            };
            return role + " " + Surname(npc.NpcId);
        }

        public static string Surname(string key)
        {
            int h = 17;
            foreach (char c in key ?? "") h = h * 31 + c;
            return Surnames[Mathf.Abs(h % Surnames.Length)];
        }

        private static string Direction(Vector3 d)
        {
            if (d.sqrMagnitude < .01f) return "頭頂";
            string[] names = { "北", "東北", "東", "東南", "南", "西南", "西", "西北" };
            float angle = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + 22.5f, 360f);
            return names[(int)(angle / 45f) % 8];
        }

        // ───────────────────────── 字幕顯示 ─────────────────────────

        private static MR2FLYNpcSpeech Instance()
        {
            if (instance != null) return instance;
            var mission = FindFirstObjectByType<MR2FLYBattlefieldMission>();
            if (mission == null) return null;
            instance = new GameObject("MR2FLY NPC Speech").AddComponent<MR2FLYNpcSpeech>();
            instance.mission = mission;
            instance.Build();
            return instance;
        }

        private bool CanHear(Vector3 speaker)
        {
            if (mission == null || !mission.IsActive || mission.Drone == null) return false;
            var drone = mission.Drone;
            if (!drone.gameObject.activeInHierarchy || !drone.IsFlying) return false;
            return Vector3.Distance(drone.transform.position, speaker) <= hearDistance;
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            var go = new GameObject("Subtitles", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0f);
            rect.pivot = new Vector2(.5f, 0f);
            rect.anchoredPosition = new Vector2(0, bottomMargin);
            rect.sizeDelta = new Vector2(1500, 260);
            label = go.AddComponent<Text>();
            label.font = MR2FLYFonts.Body;
            label.fontSize = fontSize;
            label.alignment = TextAnchor.LowerCenter;
            label.supportRichText = true;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.lineSpacing = 1.15f;
            label.color = Color.white;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, .85f);
            outline.effectDistance = new Vector2(2, -2);
            go.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .5f);
        }

        private void Update()
        {
            bool changed = lines.RemoveAll(l => Time.time >= l.until || l.speaker == null) > 0;
            // 無人機墜毀、回放或任務結束時清空
            if (lines.Count > 0 && (mission == null || !mission.IsActive || mission.Drone == null || !mission.Drone.gameObject.activeInHierarchy)) { lines.Clear(); changed = true; }
            bool fading = false;
            foreach (var l in lines) fading |= l.until - Time.time < .4f;
            if (changed || fading) Refresh();
        }

        private void Refresh()
        {
            if (label == null) return;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                float alpha = Mathf.Clamp01((l.until - Time.time) / .4f);
                string a = Mathf.RoundToInt(alpha * 255).ToString("X2");
                if (i > 0) sb.Append('\n');
                sb.Append("<color=#F2B640").Append(a).Append('>').Append(l.name).Append("</color><color=#FFFFFF").Append(a).Append(">：").Append(l.text).Append("</color>");
            }
            label.text = sb.ToString();
        }

        private void OnDestroy() { if (instance == this) { instance = null; chats.Clear(); } }
    }
}
