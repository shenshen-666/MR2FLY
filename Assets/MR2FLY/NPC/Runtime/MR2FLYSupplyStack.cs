using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 一堆實體補給箱。搬運員取貨時最上面一箱消失（出現在他手上），卸貨時這裡多出一箱。
    /// 取貨堆會定時「補貨」（物資車送來），卸貨堆會定時「消耗」（物資被拿去用），讓搬運工作持續下去。
    /// </summary>
    public sealed class MR2FLYSupplyStack : MonoBehaviour
    {
        [Tooltip("堆疊位置上的木箱物件，由下往上排序。")]
        [SerializeField] private GameObject[] crates = new GameObject[0];
        [Tooltip("開場時有幾箱。")]
        [Min(0)] [SerializeField] private int initialCount = 3;
        [Tooltip("每隔幾秒自動補一箱（物資車送貨）；0 表示不補。")]
        [Min(0f)] [SerializeField] private float restockSeconds;
        [Tooltip("每隔幾秒自動用掉一箱（物資被取用）；0 表示不消耗。")]
        [Min(0f)] [SerializeField] private float consumeSeconds;

        private int count;
        private float nextRestock, nextConsume;

        public int Count => count;
        public int Capacity => crates.Length;
        public bool HasCrate => count > 0;
        public bool HasRoom => count < crates.Length;
        public int Taken { get; private set; }
        public int Delivered { get; private set; }

        public void Configure(GameObject[] slots, int initial, float restock, float consume)
        {
            crates = slots; initialCount = initial; restockSeconds = restock; consumeSeconds = consume;
            count = Mathf.Clamp(initial, 0, slots.Length);
            Refresh();
        }

        private void Awake()
        {
            count = Mathf.Clamp(initialCount, 0, crates.Length);
            nextRestock = Time.time + restockSeconds * Random.Range(.5f, 1f);
            nextConsume = Time.time + consumeSeconds * Random.Range(.5f, 1f);
            Refresh();
        }

        private void Update()
        {
            if (restockSeconds > 0 && Time.time >= nextRestock)
            {
                nextRestock = Time.time + restockSeconds;
                if (count < crates.Length) { count++; Refresh(); }
            }
            if (consumeSeconds > 0 && Time.time >= nextConsume)
            {
                nextConsume = Time.time + consumeSeconds;
                if (count > 0) { count--; Refresh(); }
            }
        }

        public bool Take()
        {
            if (count <= 0) return false;
            count--; Taken++; Refresh();
            return true;
        }

        public bool Put()
        {
            if (count >= crates.Length) return false;
            count++; Delivered++; Refresh();
            return true;
        }

        private void Refresh()
        {
            for (int i = 0; i < crates.Length; i++)
                if (crates[i] != null) crates[i].SetActive(i < count);
        }
    }
}
