using UnityEngine;

namespace MR2FLY
{
    /// <summary>VR 中顯示的 Touch 控制器模型（Meta XR Core SDK 內建的 Quest Touch Plus 模型），放在 Resources/MR2FLY/VR/VRControllerModels。</summary>
    [CreateAssetMenu(menuName = "MR2FLY/VR Controller Models", fileName = "VRControllerModels")]
    public sealed class MR2FLYVRControllerModels : ScriptableObject
    {
        [Tooltip("左手控制器模型（Meta XR Core SDK：Meshes/MetaQuestTouchPlus/MetaQuestTouchPlus_Left.fbx）。")]
        public GameObject left;
        [Tooltip("右手控制器模型（Meta XR Core SDK：Meshes/MetaQuestTouchPlus/MetaQuestTouchPlus_Right.fbx）。")]
        public GameObject right;
    }
}
