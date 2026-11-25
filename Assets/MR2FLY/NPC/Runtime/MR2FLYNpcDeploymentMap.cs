using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYNpcDeploymentMap : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
    {
        [Tooltip("地圖格線的分割數；格號以 A、B、C…（東西）與 1、2、3…（南北，由北往南）表示。")]
        [Range(2,16)] [SerializeField] private int gridDivisions = 8;
        [Tooltip("手把左搖桿推到底時，地圖準星每秒移動的距離（以地圖寬度為 1）。")]
        [Range(.1f,2)] [SerializeField] private float padCursorSpeed = .45f;
        [Tooltip("手把左搖桿的死區；推不到這個幅度不移動準星。")]
        [Range(0,.5f)] [SerializeField] private float padDeadZone = .18f;
        private Vector2 padUv = new Vector2(.5f,.5f);
        private bool padCursor;
        private MR2FLYBattlefieldMission mission;
        private RectTransform crossH, crossV;
        private UnityEngine.UI.Text readout;
        private string idleText;

        public int GridDivisions => gridDivisions;

        public void Initialize(MR2FLYBattlefieldMission owner) { mission = owner; }

        /// <summary>滑鼠移到地圖上時顯示的十字線與座標讀數。</summary>
        public void SetHover(RectTransform horizontal,RectTransform vertical,UnityEngine.UI.Text text)
        {
            crossH = horizontal; crossV = vertical; readout = text; idleText = text.text;
            ShowCross(false);
        }

        public void OnPointerClick(PointerEventData data)
        {
            if (TryUv(data,out var uv)) mission.SelectRegion(uv);
        }

        public void OnPointerEnter(PointerEventData data) { padCursor = false; ShowCross(true); OnPointerMove(data); }
        public void OnPointerExit(PointerEventData data) { ShowCross(false); if (readout != null) readout.text = idleText; }

        public void OnPointerMove(PointerEventData data)
        {
            if (crossH == null || !TryUv(data,out var uv)) return;
            padCursor = false;
            ShowAt(uv);
        }

        /// <summary>
        /// 部署畫面的手把操作：左搖桿移動地圖準星、A 在準星處標定起飛點、X 自動選安全起飛點、
        /// 十字鍵上下／LB RB 切換任務、Y 或 Menu 部署出擊、B 返回主選單。
        /// </summary>
        private void Update()
        {
            var pad = Gamepad.current;
            if (pad == null || mission == null || mission.UI == null || !mission.UI.PlanningVisible || mission.IsActive || mission.HasResult) return;
            Vector2 stick = pad.leftStick.ReadValue();
            if (stick.magnitude > padDeadZone)
            {
                // 越推越快（平方曲線），小幅推動可以微調位置
                float amount = Mathf.InverseLerp(padDeadZone,1,stick.magnitude);
                padUv += stick.normalized*amount*amount*padCursorSpeed*Time.unscaledDeltaTime;
                padUv = new Vector2(Mathf.Clamp01(padUv.x),Mathf.Clamp01(padUv.y));
                if (!padCursor) { padCursor = true; ShowCross(true); }
            }
            if (padCursor) ShowAt(padUv);
            if (pad.buttonSouth.wasPressedThisFrame)
            {
                if (!padCursor) { padCursor = true; ShowCross(true); ShowAt(padUv); }
                mission.SelectRegion(padUv);
            }
            if (pad.buttonWest.wasPressedThisFrame)
            {
                bool found = mission.AutoSelectLaunchPoint();
                MR2FLYUISound.Play(found ? MR2FLYUISound.Cue.Select : MR2FLYUISound.Cue.Deny);
                if (found) { padUv = mission.WorldToMapUv(mission.SelectedCenter); padCursor = true; ShowCross(true); }
            }
            int count = mission.Director != null ? mission.Director.Offered.Length : 0;
            if (count > 0 && (MR2FLYMenuInput.Up || MR2FLYMenuInput.Down || pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame))
            {
                // 十字鍵（MR2FLYMenuInput 也含左搖桿，但左搖桿在這裡用來移動準星，所以只認十字鍵）
                int dir = pad.dpad.up.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame ? -1
                        : pad.dpad.down.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame ? 1 : 0;
                if (dir != 0) { MR2FLYUISound.Play(MR2FLYUISound.Cue.CardHover); mission.SelectOperation((mission.OperationIndex+dir+count)%count); }
            }
            if (pad.buttonNorth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)
            {
                if (mission.RegionSelected) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Confirm); mission.BeginMission(); }
                else { MR2FLYUISound.Play(MR2FLYUISound.Cue.Deny); mission.UI.SetMessage("先在地圖上標定起飛點（A 標定／X 自動選點）",true); }
            }
            else if (pad.buttonEast.wasPressedThisFrame) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Select); mission.BackToMenu(); }
        }

        private void ShowAt(Vector2 uv)
        {
            var rect = ((RectTransform)transform).rect;
            Vector2 local = new Vector2(rect.xMin+uv.x*rect.width,rect.yMin+uv.y*rect.height);
            crossH.anchoredPosition = new Vector2(0,local.y);
            crossV.anchoredPosition = new Vector2(local.x,0);
            var terrain = mission.BattlefieldTerrain;
            Vector3 world = terrain.GetPosition()+new Vector3(uv.x*terrain.terrainData.size.x,0,uv.y*terrain.terrainData.size.z);
            float elevation = terrain.SampleHeight(world);
            int column = Mathf.Min(gridDivisions-1,Mathf.FloorToInt(uv.x*gridDivisions));
            int row = Mathf.Min(gridDivisions-1,Mathf.FloorToInt((1-uv.y)*gridDivisions));
            readout.text = $"{(char)('A'+column)}{row+1}    X {world.x:0}   Z {world.z:0}    EL {elevation:0} m";
        }

        private void ShowCross(bool show)
        {
            if (crossH == null) return;
            crossH.gameObject.SetActive(show); crossV.gameObject.SetActive(show);
            if (show) { crossH.SetAsLastSibling(); crossV.SetAsLastSibling(); }   // 永遠畫在地名、範圍圈之上
        }

        private bool TryUv(PointerEventData data,out Vector2 uv)
        {
            var rect = (RectTransform)transform;
            uv = default;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,data.position,data.pressEventCamera ?? data.enterEventCamera,out var point)) return false;
            uv = new Vector2(Mathf.Clamp01((point.x-rect.rect.xMin)/rect.rect.width),Mathf.Clamp01((point.y-rect.rect.yMin)/rect.rect.height));
            return true;
        }
    }
}
