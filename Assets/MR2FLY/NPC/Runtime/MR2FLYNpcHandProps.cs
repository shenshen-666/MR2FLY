using System.Collections.Generic;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 依目前播放的動作自動顯示手持道具；持槍時右手一直拿著步槍。
    /// 握把座標以手指骨（食指、中指、小指、拇指）推算，因此不同骨架方向也能拿對。
    /// 放在人形 Animator 所在物件上。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class MR2FLYNpcHandProps : MonoBehaviour
    {
        [Tooltip("共用的動作道具對照表。")]
        [SerializeField] private MR2FLYNpcPropSet propSet;

        private Animator animator;
        private Transform body;
        private readonly Dictionary<MR2FLYNpcPropSet.Entry, GameObject> instances = new Dictionary<MR2FLYNpcPropSet.Entry, GameObject>();
        private readonly Dictionary<int, List<MR2FLYNpcPropSet.Entry>> byState = new Dictionary<int, List<MR2FLYNpcPropSet.Entry>>();
        private readonly Dictionary<string, Transform> mounts = new Dictionary<string, Transform>();
        private Dictionary<string, string> rifleMap;
        private int shownState = -1;
        private bool shownRifle;

        /// <summary>手上是否拿著步槍（從武器架取用）。</summary>
        public bool HasRifle { get; set; }
        public MR2FLYNpcPropSet PropSet => propSet;

        public void Configure(MR2FLYNpcPropSet set) { propSet = set; }

        private void Awake()
        {
            animator = GetComponent<Animator>();
            body = transform;
            if (propSet == null) return;
            foreach (var entry in propSet.entries)
                foreach (var state in entry.states)
                {
                    int hash = Animator.StringToHash(state);
                    if (!byState.TryGetValue(hash, out var list)) byState[hash] = list = new List<MR2FLYNpcPropSet.Entry>();
                    list.Add(entry);
                }
            rifleMap = new Dictionary<string, string>();
            foreach (var pair in propSet.rifleStateMap)
            {
                var parts = pair.Split(':');
                if (parts.Length == 2) rifleMap[parts[0]] = parts[1];
            }
        }

        /// <summary>目前手上顯示中的步槍道具（沒有則為 null）。</summary>
        public Transform Rifle => propSet != null && propSet.rifle != null && instances.TryGetValue(propSet.rifle, out var gun) && gun.activeSelf ? gun.transform : null;

        /// <summary>持槍時把一般動作換成持步槍版本；Animator 沒有該狀態時維持原狀。</summary>
        public string MapState(string state)
        {
            if (!HasRifle || rifleMap == null || !rifleMap.TryGetValue(state, out var mapped)) return state;
            return animator.HasState(0, Animator.StringToHash(mapped)) ? mapped : state;
        }

        private void LateUpdate()
        {
            if (propSet == null) return;
            var info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            int state = info.shortNameHash;
            bool dead = state == DeathHash;
            bool rifle = HasRifle && !dead;
            if (rifle) AimRifle();
            if (state == shownState && rifle == shownRifle) return;
            shownState = state;
            shownRifle = rifle;
            foreach (var pair in instances) pair.Value.SetActive(false);
            if (rifle) Show(propSet.rifle);
            if (!dead && byState.TryGetValue(state, out var list))
                foreach (var entry in list)
                    if (!rifle || entry.mount != NpcPropMount.RightHand) Show(entry);
        }

        private static readonly int DeathHash = Animator.StringToHash("Death");

        /// <summary>
        /// 步槍是雙手武器：握把在右手，槍管指向左手（護木），每幀依動畫姿勢重新對準，
        /// 因此待機、跑步、射擊各動作都能自然持槍。
        /// </summary>
        private void AimRifle()
        {
            if (!instances.TryGetValue(propSet.rifle, out var gun) || !gun.activeSelf) return;
            var right = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (right == null || left == null) return;
            var mount = gun.transform.parent;
            Vector3 grip = mount != null ? mount.position : right.position;
            Vector3 support = left.position;
            var leftMiddle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            if (leftMiddle != null) support = (left.position + leftMiddle.position) * .5f;
            Vector3 barrel = support - grip;
            if (barrel.sqrMagnitude < .01f) barrel = body.forward;
            Vector3 up = Vector3.ProjectOnPlane(body.up, barrel.normalized);
            gun.transform.SetPositionAndRotation(grip, Quaternion.LookRotation(barrel.normalized, up.sqrMagnitude > .001f ? up : Vector3.up));
        }

        private void Show(MR2FLYNpcPropSet.Entry entry)
        {
            if (entry == null || entry.prefab == null) return;
            if (!instances.TryGetValue(entry, out var prop))
            {
                var mount = Mount(entry);
                if (mount == null) return;
                prop = Instantiate(entry.prefab, mount);
                prop.name = entry.prefab.name;
                prop.transform.localPosition = entry.position;
                prop.transform.localRotation = Quaternion.Euler(entry.rotation);
                prop.transform.localScale = Vector3.one * entry.scale;
                foreach (var collider in prop.GetComponentsInChildren<Collider>()) Destroy(collider);
                foreach (var renderer in prop.GetComponentsInChildren<Renderer>()) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                instances[entry] = prop;
            }
            prop.SetActive(true);
        }

        /// <summary>取得（或建立）掛點；手部掛點依手指骨算出握把方向，並抵銷骨架縮放。</summary>
        private Transform Mount(MR2FLYNpcPropSet.Entry entry)
        {
            string key = entry.mount + "/" + entry.frame;
            if (mounts.TryGetValue(key, out var existing)) return existing;
            Transform mount;
            if (entry.mount == NpcPropMount.Body)
            {
                mount = new GameObject("Prop Mount Body").transform;
                mount.SetParent(body, false);
                var bodyScale = body.lossyScale;
                mount.localScale = new Vector3(1f / Mathf.Max(.001f, bodyScale.x), 1f / Mathf.Max(.001f, bodyScale.y), 1f / Mathf.Max(.001f, bodyScale.z));
            }
            else
            {
                bool right = entry.mount == NpcPropMount.RightHand;
                var hand = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                if (hand == null) return null;
                var index = animator.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
                var middle = animator.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                var little = animator.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
                var thumb = animator.GetBoneTransform(right ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal);
                var forearm = animator.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                mount = new GameObject("Prop Mount " + key).transform;
                mount.SetParent(hand, false);
                if (index != null && middle != null && little != null)
                {
                    Vector3 fingers = (middle.position - hand.position).normalized;
                    Vector3 across = (index.position - little.position).normalized;          // 小指 → 食指（拇指側）
                    across = Vector3.ProjectOnPlane(across, fingers).normalized;
                    Vector3 palm = Vector3.Cross(fingers, across).normalized;
                    Vector3 palmCenter = (hand.position + index.position + little.position) / 3f;
                    if (thumb != null && Vector3.Dot(palm, thumb.position - palmCenter) < 0) palm = -palm; // 掌心朝拇指那側
                    Vector3 fist = hand.position + fingers * .075f * hand.lossyScale.x + palm * .03f * hand.lossyScale.x;
                    Quaternion rotation;
                    switch (entry.frame)
                    {
                        case NpcGripFrame.Palm:
                            rotation = Quaternion.LookRotation(fingers, palm);
                            fist = hand.position + fingers * .06f * hand.lossyScale.x + palm * .02f * hand.lossyScale.x;
                            break;
                        case NpcGripFrame.PistolGrip:
                            Vector3 arm = forearm != null ? (hand.position - forearm.position).normalized : fingers;
                            rotation = Quaternion.LookRotation(arm, across);
                            break;
                        default:
                            rotation = Quaternion.LookRotation(fingers, across);
                            break;
                    }
                    mount.SetPositionAndRotation(fist, rotation);
                }
                var scale = hand.lossyScale;
                mount.localScale = new Vector3(1f / Mathf.Max(.001f, scale.x), 1f / Mathf.Max(.001f, scale.y), 1f / Mathf.Max(.001f, scale.z));
            }
            mounts[key] = mount;
            return mount;
        }
    }
}
