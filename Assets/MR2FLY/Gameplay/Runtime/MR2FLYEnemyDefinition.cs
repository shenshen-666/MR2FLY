using UnityEngine;

namespace MR2FLY
{
    [CreateAssetMenu(fileName = "EnemyDefinition", menuName = "MR2FLY/敵人種類")]
    public sealed class MR2FLYEnemyDefinition : ScriptableObject
    {
        [Tooltip("玩家在敵人配置面板看到的種類名稱。")]
        [SerializeField] private string displayName = "敵人士兵";
        [Tooltip("此種類的敵人 Prefab；根節點原點應位於腳底，正前方為本地 +Z。目前使用既有士兵 AI 與單目標計分。")]
        [SerializeField] private GameObject prefab;

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public GameObject Prefab => prefab;
    }
}
