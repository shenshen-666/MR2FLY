using System;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>道具掛點：右手、左手（以手指骨推算的握把座標），或身體（角色根座標，例如推車）。</summary>
    public enum NpcPropMount { RightHand, LeftHand, Body }

    /// <summary>手的座標系：拳握（工具握把穿過拳心）、手掌（平放在掌心）、手槍握把（槍管沿前臂向前）。</summary>
    public enum NpcGripFrame { Fist, Palm, PistolGrip }

    /// <summary>
    /// 動作與手持道具的對照表（全體 NPC 共用一份）：播放某些動作時，自動在手上顯示對應道具，
    /// 例如吃東西拿飯盒與湯匙、劈柴拿斧頭、倒油拿油桶、推車時身前出現手推車。
    /// </summary>
    [CreateAssetMenu(menuName = "MR2FLY/NPC Prop Set")]
    public sealed class MR2FLYNpcPropSet : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("顯示此道具的 Animator 狀態名稱。")]
            public string[] states = new string[0];
            [Tooltip("道具模型。")]
            public GameObject prefab;
            [Tooltip("掛在哪隻手或身上。")]
            public NpcPropMount mount;
            [Tooltip("手的座標系；掛在身上時不使用。")]
            public NpcGripFrame frame;
            [Tooltip("相對掛點的位移（公尺）。")]
            public Vector3 position;
            [Tooltip("相對掛點的旋轉（度）。")]
            public Vector3 rotation;
            [Tooltip("縮放倍率。")]
            [Min(.01f)] public float scale = 1f;
        }

        [Tooltip("依動作顯示的道具。")]
        public Entry[] entries = new Entry[0];
        [Tooltip("從武器架取用的步槍；持槍時一直顯示在右手。")]
        public Entry rifle = new Entry();
        [Tooltip("持槍時的動作替換：一般動作名稱 → 持步槍版本（例如 Idle → RifleIdle）。")]
        public string[] rifleStateMap = { "Idle:RifleIdle", "Walk:RifleRun", "Run:RifleRun", "Aim:RifleAim", "Shoot:RifleShoot", "Crouch:RifleAim" };
    }
}
