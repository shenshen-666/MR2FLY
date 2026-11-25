using System.Collections.Generic;
using UnityEngine;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYBridgeTraffic : MonoBehaviour
    {
        [Tooltip("橋面中心至任一端的距離，單位公尺；車輛離開橋端與車身安全距離後才放行下一台。")]
        [Min(1f)] public float halfLength=18f;
        [Tooltip("橋面整體寬度，單位公尺；只允許單車通行，避免放大車體在橋上交會。")]
        [Min(1f)] public float width=9.5f;
        private readonly Queue<MonoBehaviour> queue=new Queue<MonoBehaviour>();
        private MonoBehaviour owner;   // 坦克巡邏或任務車輛
        private bool entered;
        private float reservedAt;
        public MonoBehaviour Occupant => owner;
        public int CompletedCrossings { get; private set; }

        public bool RequestPassage(MonoBehaviour vehicle)
        {
            if(owner==vehicle)return true;
            if(!queue.Contains(vehicle))queue.Enqueue(vehicle);
            while(queue.Count>0 && queue.Peek()==null)queue.Dequeue();
            if(owner!=null || queue.Peek()!=vehicle)return false;
            owner=queue.Dequeue();entered=false;reservedAt=Time.time;return true;
        }
        /// <summary>車輛放棄過橋（路邊讓道、轉去攔截、被炸毀）：還沒上橋就讓出通行權並離開排隊。</summary>
        public void Release(MonoBehaviour vehicle)
        {
            if(owner==vehicle && !entered)owner=null;
            if(!queue.Contains(vehicle))return;
            var rest=new List<MonoBehaviour>(queue);rest.Remove(vehicle);
            queue.Clear();foreach(var v in rest)queue.Enqueue(v);
        }
        private void Update()
        {
            if(owner==null)return;
            Vector3 p=transform.InverseTransformPoint(owner.transform.position);
            if(Mathf.Abs(p.x)<halfLength && Mathf.Abs(p.z)<width)entered=true;
            if(entered && Mathf.Abs(p.x)>halfLength+12f){CompletedCrossings++;owner=null;}
            else if(!entered && Time.time-reservedAt>90f)owner=null;
        }
    }
}
