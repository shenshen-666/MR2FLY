using System;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>任務流程：決定敵方編組如何生成、移動與「完成任務」。</summary>
    public enum OperationFlow
    {
        /// <summary>車隊（乘員已在車上）從出發點開往目的地。</summary>
        Convoy,
        /// <summary>士兵步行集合、上車後才出發。</summary>
        MusterThenDrive,
        /// <summary>人物步行到上車點，搭等候中的車輛離開。</summary>
        WalkThenPickup,
        /// <summary>車輛開到射擊點，下車架設迫擊砲，架設完成即開火。</summary>
        DriveThenSetup,
        /// <summary>徒步運補：搬運兵扛箱沿路步行到目的地。</summary>
        FootMarch,
        /// <summary>車輛送到下車點，小隊徒步登上高地，停留一段時間完成觀測。</summary>
        DriveThenObserve,
    }

    /// <summary>主要目標類型：每個任務都能以一次撞擊完成。</summary>
    public enum OperationObjective { Person, Vehicle, Mortar }

    public enum OperationVehicleKind { LightTactical, TroopTruck, CargoTruck, Tank }

    [Serializable]
    public struct OperationVehicleSpec
    {
        [Tooltip("車型：輕型戰術車（有車頂機槍）、帆布運兵卡車、平頭貨卡、坦克。")]
        public OperationVehicleKind kind;
        [Tooltip("除駕駛外的乘客人數（不含指定目標）。")]
        [Range(0, 8)] public int passengers;
        [Tooltip("是否有車頂機槍手（只對輕型戰術車有效）。")]
        public bool gunner;
        [Tooltip("指定目標人物坐在這台車上。")]
        public bool carriesTarget;
        [Tooltip("這台車本身就是主要摧毀目標。")]
        public bool isObjective;
        [Tooltip("載運彈藥：被摧毀時殉爆，殉爆半徑（公尺）；0 表示一般貨物。")]
        [Min(0)] public float ammoBlastRadius;
    }

    /// <summary>一種任務的完整設定；在 MR2FLYOperationDirector 的 Inspector 中可逐項調整。</summary>
    [Serializable]
    public sealed class MR2FLYOperation
    {
        [Tooltip("任務名稱（部署畫面卡片標題）。")]
        public string title;
        [Tooltip("英文代號（卡片右上角）。")]
        public string codename;
        [Tooltip("任務說明：敵方要做什麼。")]
        [TextArea(2, 4)] public string briefing;
        [Tooltip("玩家目標的簡短描述（飛行 HUD 顯示）。")]
        public string objectiveText;
        [Tooltip("任務流程。")]
        public OperationFlow flow;
        [Tooltip("主要目標類型。")]
        public OperationObjective objective;
        [Tooltip("出發地點：部署地圖地點的索引（0 北部哨站、1 東部觀測區、2 補給營地、3 南部入口）。")]
        [Range(0, 3)] public int from;
        [Tooltip("目的地：部署地圖地點的索引；必須與出發地相鄰（沿四營環狀調度道路）。")]
        [Range(0, 3)] public int to;
        [Tooltip("只走路線的這一段（0~1）：x＝起點比例、y＝終點比例。架設點、下車點用終點比例決定。")]
        public Vector2 routeSpan;
        [Tooltip("參與的車輛（依車隊順序，第一台為領車）。")]
        public OperationVehicleSpec[] vehicles;
        [Tooltip("徒步人員數（不含目標）：集合上車的士兵、搬運兵、護衛或偵察隊員；車隊流程時為徒步跟隨領車的步兵。")]
        [Range(0, 8)] public int footSoldiers;
        [Tooltip("指定目標以徒步開始（WalkThenPickup／FootMarch 等流程）。")]
        public bool targetOnFoot;
        [Tooltip("架設或觀測需要的秒數；倒數結束即敵方完成任務。")]
        [Min(0)] public float holdSeconds;
        [Tooltip("徒步人員遇到無人機時的個性：膽小（逃得遠）或中性。")]
        public bool timidFootSoldiers;
        [Tooltip("完成任務時的失敗原因（結算畫面）。")]
        public string failureText;

        public bool HasTargetPerson => objective == OperationObjective.Person;
    }

    /// <summary>預設的 10 種任務。</summary>
    public static class MR2FLYOperationCatalog
    {
        private const int North = 0, East = 1, Supply = 2, South = 3;

        private static OperationVehicleSpec V(OperationVehicleKind kind, int passengers,
            bool gunner = false, bool target = false, bool objective = false, float ammo = 0) =>
            new OperationVehicleSpec { kind = kind, passengers = passengers, gunner = gunner, carriesTarget = target, isObjective = objective, ammoBlastRadius = ammo };

        public static MR2FLYOperation[] Defaults() => new[]
        {
            new MR2FLYOperation
            {
                title = "運兵攔截", codename = "TROOP TRANSPORT", flow = OperationFlow.Convoy, objective = OperationObjective.Person,
                briefing = "帆布運兵卡車載著敵方指揮官與一個班的士兵，從補給營地開往北部哨站增援。",
                objectiveText = "擊斃車上的指揮官", from = Supply, to = North, routeSpan = new Vector2(0, 1),
                vehicles = new[] { V(OperationVehicleKind.TroopTruck, 6, target: true) },
                failureText = "增援部隊抵達北部哨站",
            },
            new MR2FLYOperation
            {
                title = "軍官座車", codename = "VIP ESCORT", flow = OperationFlow.Convoy, objective = OperationObjective.Person,
                briefing = "一名高階軍官搭乘輕型戰術車，由坦克護衛，從北部哨站前往東部觀測區視察。",
                objectiveText = "擊斃座車內的軍官", from = North, to = East, routeSpan = new Vector2(0, 1),
                vehicles = new[]
                {
                    V(OperationVehicleKind.LightTactical, 1, gunner: true, target: true),
                    V(OperationVehicleKind.Tank, 1),
                },
                failureText = "軍官安全抵達東部觀測區",
            },
            new MR2FLYOperation
            {
                title = "彈藥車隊", codename = "AMMO RUN", flow = OperationFlow.Convoy, objective = OperationObjective.Vehicle,
                briefing = "兩台貨卡從東部觀測區開往南部入口：前車載運彈藥，後車載護衛士兵。",
                objectiveText = "摧毀載運彈藥的貨卡（會殉爆）", from = East, to = South, routeSpan = new Vector2(0, 1),
                vehicles = new[]
                {
                    V(OperationVehicleKind.CargoTruck, 0, objective: true, ammo: 22f),
                    V(OperationVehicleKind.CargoTruck, 5),
                },
                failureText = "彈藥送達南部入口",
            },
            new MR2FLYOperation
            {
                title = "換防集結", codename = "SHIFT CHANGE", flow = OperationFlow.MusterThenDrive, objective = OperationObjective.Person,
                briefing = "南部入口的換防士兵正在集合上車，由一名士官帶隊開往補給營地。",
                objectiveText = "擊斃帶隊士官（上車前後皆可）", from = South, to = Supply, routeSpan = new Vector2(0, 1),
                vehicles = new[] { V(OperationVehicleKind.TroopTruck, 0) },
                footSoldiers = 5, targetOnFoot = true,
                failureText = "換防部隊抵達補給營地",
            },
            new MR2FLYOperation
            {
                title = "裝甲調度", codename = "ARMOR REDEPLOY", flow = OperationFlow.Convoy, objective = OperationObjective.Vehicle,
                briefing = "一輛坦克從補給營地調往南部入口加強防線，一個步兵班徒步跟在坦克後方移動。坦克裝甲厚，必須直接命中。",
                objectiveText = "直接命中摧毀坦克", from = Supply, to = South, routeSpan = new Vector2(0, 1),
                vehicles = new[] { V(OperationVehicleKind.Tank, 2, objective: true) },
                footSoldiers = 4,
                failureText = "坦克抵達南部入口防線",
            },
            new MR2FLYOperation
            {
                title = "情報交接", codename = "INTEL COURIER", flow = OperationFlow.WalkThenPickup, objective = OperationObjective.Person,
                briefing = "信差帶著情報步行到上車點，搭等候的輕型戰術車送往北部哨站。",
                objectiveText = "在情報送達前擊斃信差", from = East, to = North, routeSpan = new Vector2(0, 1),
                vehicles = new[] { V(OperationVehicleKind.LightTactical, 0, gunner: true) },
                targetOnFoot = true, timidFootSoldiers = true,
                failureText = "情報送達北部哨站",
            },
            new MR2FLYOperation
            {
                title = "高官撤離", codename = "EXFIL", flow = OperationFlow.WalkThenPickup, objective = OperationObjective.Person,
                briefing = "敵方高官在兩名護衛陪同下走出東部觀測區，搭乘座車撤往南部入口。",
                objectiveText = "擊斃撤離中的高官", from = East, to = South, routeSpan = new Vector2(0, 1),
                vehicles = new[] { V(OperationVehicleKind.LightTactical, 0, gunner: true) },
                footSoldiers = 2, targetOnFoot = true,
                failureText = "高官撤離至南部入口",
            },
            new MR2FLYOperation
            {
                title = "迫擊砲陣地", codename = "MORTAR SETUP", flow = OperationFlow.DriveThenSetup, objective = OperationObjective.Mortar,
                briefing = "砲組搭貨卡從北部哨站出發，到半路高地下車架設迫擊砲，準備砲擊東部觀測區。",
                objectiveText = "在架設完成前摧毀迫擊砲", from = North, to = East, routeSpan = new Vector2(0, .6f),
                vehicles = new[] { V(OperationVehicleKind.CargoTruck, 3) },
                holdSeconds = 75,
                failureText = "迫擊砲架設完成並開火",
            },
            new MR2FLYOperation
            {
                title = "徒步運補", codename = "FOOT SUPPLY", flow = OperationFlow.FootMarch, objective = OperationObjective.Person,
                briefing = "道路被炸斷，四名搬運兵由一名領隊帶著，扛彈藥箱從半路步行送往南部入口。",
                objectiveText = "擊斃搬運隊領隊", from = Supply, to = South, routeSpan = new Vector2(.45f, 1),
                footSoldiers = 4, targetOnFoot = true, timidFootSoldiers = true,
                failureText = "補給送達南部入口",
            },
            new MR2FLYOperation
            {
                title = "偵察滲透", codename = "RECON TEAM", flow = OperationFlow.DriveThenObserve, objective = OperationObjective.Person,
                briefing = "偵察小隊搭輕型戰術車從南部入口出發，在半路下車徒步登上高地，建立觀測哨回報我軍位置。",
                objectiveText = "擊斃偵察小隊長", from = South, to = East, routeSpan = new Vector2(0, .7f),
                vehicles = new[] { V(OperationVehicleKind.LightTactical, 2, target: true) },
                holdSeconds = 90,
                failureText = "偵察小隊完成觀測回報",
            },
        };
    }
}
