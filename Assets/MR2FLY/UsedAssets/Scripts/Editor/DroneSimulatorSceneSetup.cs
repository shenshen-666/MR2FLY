#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    internal static class DroneSimulatorSceneSetup
    {
        private const string ScenePath = "Assets/MR2FLY/Scenes/QuestDev.unity";
        private const string DronePrefabPath = "Assets/MR2FLY/UsedAssets/ReconDrone/Prefabs/_Drone [Quad].prefab";
        private const string FlightClipPath = "Assets/MR2FLY/UsedAssets/ReconDrone/Audio/Quadcopter_StudioClose_Loop.wav";
        private const string ImpactClipPath = "Assets/MR2FLY/UsedAssets/ReconDrone/Audio/Drone [impact].mp3";

        [MenuItem("MR2FLY/Drone/Rebuild Simple Drone Scene")]
        public static void CreateBasicDroneSimulatorScene()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            RemoveDebugAndInteractionObjects();
            GameObject drone = FindOrCreateDrone();
            ConfigureDrone(drone);
            AttachCameraRigToDrone(drone);
            ConfigureFloor();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[MR2FLY] Simple drone scene rebuilt.");
        }

        private static GameObject FindOrCreateDrone()
        {
            GameObject existing = GameObject.Find("MR2FLY Drone");
            if (existing != null)
                return existing;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DronePrefabPath);
            GameObject drone = prefab != null ? (GameObject)PrefabUtility.InstantiatePrefab(prefab) : GameObject.CreatePrimitive(PrimitiveType.Cube);
            drone.name = "MR2FLY Drone";
            drone.transform.SetPositionAndRotation(new Vector3(0f, 0.201f, 0f), Quaternion.identity);
            return drone;
        }

        private static void ConfigureDrone(GameObject drone)
        {
            RemoveMissingScripts(drone);
            RemoveComponentsByName(drone, "MR2FLYDroneRotorSpinner", "MR2FLYDroneAudioController", "MR2FLYDroneFirstPersonView");
            RemoveUnwantedAudioChildren(drone);

            Rigidbody body = GetOrAdd<Rigidbody>(drone);
            body.mass = 1.2f;
            body.isKinematic = true;
            body.useGravity = false;
            body.linearDamping = 1.5f;
            body.angularDamping = 6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ |
                               RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.centerOfMass = new Vector3(0f, -0.15f, 0f);

            foreach (Collider collider in drone.GetComponentsInChildren<Collider>(true))
                collider.isTrigger = false;

            MR2FLYDroneController controller = GetOrAdd<MR2FLYDroneController>(drone);
            AudioSource flightSource = GetOrAdd<AudioSource>(drone);
            flightSource.playOnAwake = false;
            flightSource.loop = true;
            flightSource.volume = 0f;
            flightSource.spatialBlend = 0f;
            flightSource.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(FlightClipPath);
            flightSource.enabled = true;

            SetObject(controller, "bodyVisual", FindChild(drone.transform, "Root") ?? FindChild(drone.transform, "Quad [Mesh]"));
            SetArray(controller, "rotors", drone.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.IndexOf("Propeller", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(t => t.name)
                .Cast<UnityEngine.Object>()
                .ToArray());
            SetObject(controller, "flightSource", flightSource);
            SetObject(controller, "flightClip", AssetDatabase.LoadAssetAtPath<AudioClip>(FlightClipPath));
            SetObject(controller, "impactClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ImpactClipPath));
            EditorUtility.SetDirty(drone);
        }

        private static void AttachCameraRigToDrone(GameObject drone)
        {
            Transform target = FindChild(drone.transform, "FPSView") ?? drone.transform;
            Transform attachedRig = FindChild(target, "OVRCameraRig");
            GameObject rig = attachedRig != null ? attachedRig.gameObject :
                FindSceneObject("OVRCameraRig") ?? FindSceneObject("Camera Rig") ?? FindSceneObject("Interaction Rig");
            Camera desktopCamera = Camera.main;

            if (rig != null)
            {
                foreach (OVRCameraRig other in UnityEngine.Object.FindObjectsByType<OVRCameraRig>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (other.gameObject != rig)
                        other.gameObject.SetActive(false);

                RemoveMissingScripts(rig);
                StripPhysicsFromRig(rig);
                ConfigureFirstPersonVisibility(drone, rig);
                OVRManager manager = rig.GetComponent<OVRManager>();
                if (manager != null)
                {
                    manager.usePositionTracking = false;
                    manager.useRotationTracking = true;
                }
                rig.transform.SetParent(target, false);
                rig.transform.localPosition = Vector3.zero;
                rig.transform.localRotation = Quaternion.identity;
                rig.transform.localScale = Vector3.one;
                EditorUtility.SetDirty(rig);
                return;
            }

            if (desktopCamera == null)
            {
                GameObject cameraObject = new GameObject("Drone Desktop Camera");
                desktopCamera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
                desktopCamera.tag = "MainCamera";
            }

            desktopCamera.transform.SetParent(target, false);
            desktopCamera.transform.localPosition = Vector3.zero;
            desktopCamera.transform.localRotation = Quaternion.identity;
        }

        private static void StripPhysicsFromRig(GameObject rig)
        {
            foreach (Rigidbody rigidbody in rig.GetComponentsInChildren<Rigidbody>(true))
                UnityEngine.Object.DestroyImmediate(rigidbody, true);
            foreach (Collider collider in rig.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(collider, true);
            foreach (Renderer renderer in rig.GetComponentsInChildren<Renderer>(true))
                if (renderer.name.IndexOf("hand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    renderer.name.IndexOf("controller", StringComparison.OrdinalIgnoreCase) >= 0)
                    renderer.enabled = false;
        }

        private static void ConfigureFirstPersonVisibility(GameObject drone, GameObject rig)
        {
            int droneLayer = LayerMask.NameToLayer("DroneBody");
            foreach (Renderer renderer in drone.GetComponentsInChildren<Renderer>(true))
                if (!renderer.transform.IsChildOf(rig.transform))
                    renderer.gameObject.layer = droneLayer;
            foreach (Camera camera in rig.GetComponentsInChildren<Camera>(true))
                camera.cullingMask &= ~(1 << droneLayer);
        }

        private static void RemoveDebugAndInteractionObjects()
        {
            foreach (GameObject go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (go == null || !go.scene.IsValid())
                    continue;

                string n = go.name;
                if (n == "Reference Cube" ||
                    n.IndexOf("[BuildingBlock]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("OVRInteractionComprehensive", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("HandGrabInstallationRoutine", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    UnityEngine.Object.DestroyImmediate(go, true);
                }
            }
        }

        private static void ConfigureFloor()
        {
            GameObject floor = GameObject.Find("Floor");
            if (floor == null)
                return;

            floor.transform.localScale = new Vector3(8f, 1f, 8f);
            foreach (Rigidbody body in floor.GetComponentsInChildren<Rigidbody>(true))
                UnityEngine.Object.DestroyImmediate(body, true);
        }

        private static void RemoveUnwantedAudioChildren(GameObject drone)
        {
            foreach (Transform child in drone.GetComponentsInChildren<Transform>(true).ToArray())
            {
                string n = child.name.ToLowerInvariant();
                if (n.Contains("police") || n.Contains("radio") || n.Contains("siren") || n.Contains("chatter"))
                    UnityEngine.Object.DestroyImmediate(child.gameObject, true);
            }
        }

        private static void RemoveMissingScripts(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        }

        private static void RemoveComponentsByName(GameObject root, params string[] names)
        {
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null)
                    continue;
                string typeName = behaviour.GetType().Name;
                if (names.Any(name => typeName == name))
                    UnityEngine.Object.DestroyImmediate(behaviour, true);
            }
        }

        private static T GetOrAdd<T>(GameObject gameObject) where T : Component
        {
            T existing = gameObject.GetComponent<T>();
            return existing != null ? existing : gameObject.AddComponent<T>();
        }

        private static Transform FindChild(Transform root, string childName)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name.Equals(childName, StringComparison.OrdinalIgnoreCase))
                    return child;
            return null;
        }

        private static GameObject FindSceneObject(string namePart)
        {
            return UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(go => go.scene.IsValid() && go.name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void SetObject(UnityEngine.Object target, string propertyName, UnityEngine.Object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;
            property.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        private static void SetArray(UnityEngine.Object target, string propertyName, UnityEngine.Object[] values)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
                return;
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }
    }
}
#endif
