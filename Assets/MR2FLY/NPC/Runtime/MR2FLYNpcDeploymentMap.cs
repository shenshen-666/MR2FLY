using UnityEngine;
using UnityEngine.EventSystems;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYNpcDeploymentMap : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
    {
        [Tooltip("地圖格線的分割數；格號以 A、B、C…（東西）與 1、2、3…（南北，由北往南）表示。")]
        [Range(2,16)] [SerializeField] private int gridDivisions = 8;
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

        public void OnPointerEnter(PointerEventData data) { ShowCross(true); OnPointerMove(data); }
        public void OnPointerExit(PointerEventData data) { ShowCross(false); if (readout != null) readout.text = idleText; }

        public void OnPointerMove(PointerEventData data)
        {
            if (crossH == null || !TryUv(data,out var uv)) return;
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
