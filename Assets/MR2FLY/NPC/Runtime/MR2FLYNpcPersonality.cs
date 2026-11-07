using System;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>個性數值；中性值（0.5／1／1／1）與沒有個性元件時的行為完全相同。</summary>
    [Serializable]
    public struct NpcPersonalityTraits
    {
        [Tooltip("膽量：0 極膽小（只想躲、跑得遠、不會去查看或拿槍），0.5 一般，1 很勇敢（較常查看與應戰）。")]
        [Range(0f, 1f)] public float bravery;
        [Tooltip("警覺：聽覺距離與發現速度的倍率；越高越容易察覺動靜、確認目擊越快。")]
        [Range(.5f, 2f)] public float alertness;
        [Tooltip("驚嚇記憶：威脅消失後多久才敢回到平常作息的倍率；越高越久。")]
        [Range(.5f, 3f)] public float fearMemory;
        [Tooltip("逃跑距離：認為「安全」所需距離的倍率；越高逃得越遠。")]
        [Range(.5f, 2.5f)] public float fleeDistance;

        public static NpcPersonalityTraits Neutral => new NpcPersonalityTraits { bravery = .5f, alertness = 1f, fearMemory = 1f, fleeDistance = 1f };
        /// <summary>膽小：一點動靜就躲、逃得遠、很久才敢出來，不會主動查看。</summary>
        public static NpcPersonalityTraits Timid => new NpcPersonalityTraits { bravery = .1f, alertness = 1.4f, fearMemory = 2f, fleeDistance = 1.6f };

        /// <summary>恐懼程度 -1（勇敢）～ 0（一般）～ 1（膽小）。</summary>
        public float Fear => Mathf.Clamp((.5f - bravery) * 2f, -1f, 1f);
    }

    /// <summary>
    /// NPC 個性：影響威脅反應的評分（躲藏／逃跑／查看／取槍）、察覺能力、逃跑距離與回神時間。
    /// 掛在 NPC 根物件（與 MR2FLYNpcAwareness 同一物件）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MR2FLYNpcPersonality : MonoBehaviour
    {
        [Tooltip("這個人的個性數值。")]
        [SerializeField] private NpcPersonalityTraits traits = NpcPersonalityTraits.Neutral;
        [Tooltip("顯示在無人機掃描標籤上的個性描述（可留空）。")]
        [SerializeField] private string label;

        public NpcPersonalityTraits Traits => traits;
        public string Label => label;

        public void Configure(NpcPersonalityTraits value, string description) { traits = value; label = description; }
    }
}
