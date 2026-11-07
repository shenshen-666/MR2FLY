using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 槍架上的實體步槍：每個槍位一把。人員取槍時那一把從架上消失（出現在他手上），
    /// 歸還時放回空槍位。架上沒槍時，無法再取槍。
    /// </summary>
    public sealed class MR2FLYWeaponRack : MonoBehaviour
    {
        [Tooltip("各槍位上的步槍物件（依槍位順序）。")]
        [SerializeField] private GameObject[] rifles = new GameObject[0];

        public int Capacity => rifles.Length;
        public int Available
        {
            get
            {
                int n = 0;
                foreach (var rifle in rifles) if (rifle != null && rifle.activeSelf) n++;
                return n;
            }
        }
        public int TakenTotal { get; private set; }
        public int ReturnedTotal { get; private set; }

        public void Configure(GameObject[] slots) { rifles = slots; }

        /// <summary>取走離取用者最近的一把；架上沒槍回傳 false。</summary>
        public bool TryTake(Vector3 from)
        {
            GameObject best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var rifle in rifles)
            {
                if (rifle == null || !rifle.activeSelf) continue;
                float d = (rifle.transform.position - from).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = rifle; }
            }
            if (best == null) return false;
            best.SetActive(false);
            TakenTotal++;
            return true;
        }

        /// <summary>把槍放回離歸還者最近的空槍位。</summary>
        public bool TryReturn(Vector3 from)
        {
            GameObject best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var rifle in rifles)
            {
                if (rifle == null || rifle.activeSelf) continue;
                float d = (rifle.transform.position - from).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = rifle; }
            }
            if (best == null) return false;
            best.SetActive(true);
            ReturnedTotal++;
            return true;
        }
    }
}
