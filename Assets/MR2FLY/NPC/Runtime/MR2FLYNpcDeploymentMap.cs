using UnityEngine;
using UnityEngine.EventSystems;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYNpcDeploymentMap : MonoBehaviour, IPointerClickHandler
    {
        private MR2FLYBattlefieldMission mission;
        public void Initialize(MR2FLYBattlefieldMission owner) { mission = owner; }
        public void OnPointerClick(PointerEventData data)
        {
            var rect = (RectTransform)transform;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,data.position,data.pressEventCamera,out var point))
                mission.SelectRegion(new Vector2((point.x-rect.rect.xMin)/rect.rect.width,(point.y-rect.rect.yMin)/rect.rect.height));
        }
    }
}
