using UnityEngine;

namespace MR2FLY.NPC
{
    [CreateAssetMenu(menuName = "MR2FLY/NPC 外貌", fileName = "NpcAppearance")]
    public sealed class MR2FLYNpcAppearance : ScriptableObject
    {
        [Tooltip("玩家在部署畫面看到的目標外貌名稱。")]
        [SerializeField] private string displayName;
        [Tooltip("至少列出兩項可從無人機辨認的特徵，並與此 Prefab 一致。")]
        [SerializeField] private string visualTraits;
        [Tooltip("目標人物 Prefab，須包含已重定向的 Animator、NavMeshAgent 與 NPC 職務元件。")]
        [SerializeField] private GameObject prefab;
        [Tooltip("由這個 Prefab 實際渲染的外貌照片，避免照片與生成結果不符。")]
        [SerializeField] private Texture2D portrait;
        public string DisplayName => displayName;
        public string VisualTraits => visualTraits;
        public GameObject Prefab => prefab;
        public Texture2D Portrait => portrait;
    }
}
