#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    public static class MR2FLYBattlefieldRouteDetails
    {
        private const float BridgeZ = -235f;
        private const float FordZ = -305f;
        private const float BridgeSpan = 38f;
        private const float BridgeWidth = 5.4f;

        private sealed class Art
        {
            public Mesh timber;
            public Mesh duckboards;
            public Mesh retainingPanel;
            public Mesh stone;
            public Material wood;
            public Material darkWood;
            public Material metal;
            public Material stoneMaterial;
            public Material lampGlass;
        }

        private readonly struct Piece
        {
            public readonly Vector3 position;
            public readonly Vector3 scale;
            public readonly Quaternion rotation;

            public Piece(Vector3 position, Vector3 scale, float yaw = 0f)
            {
                this.position = position;
                this.scale = scale;
                rotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        public static void Build(Scene scene, Terrain terrain, Transform environment, string generatedFolder,
            Vector2[] trenchLine)
        {
            if (!scene.IsValid() || terrain == null || environment == null || trenchLine == null || trenchLine.Length < 2)
                throw new ArgumentException("Route details require a valid Scene, Terrain, environment and trench route.");

            Art art = CreateArt(generatedFolder);
            BuildTrenches(terrain, environment, trenchLine, art);
            Transform oldBridge = environment.Find("River/Broken Bridge And Ford");
            if (oldBridge != null)
                UnityEngine.Object.DestroyImmediate(oldBridge.gameObject);
            BuildBrokenBridge(terrain, environment, art);
            BuildFord(terrain, environment, art);
        }

        private static void BuildTrenches(Terrain terrain, Transform environment, Vector2[] route, Art art)
        {
            Transform root = ReplaceChild(environment, "Trenches");
            Transform boards = Child(root, "Duckboards");
            Transform walls = Child(root, "RetainingWalls");
            Transform supplies = Child(root, "SupplyRecesses");
            Transform lamps = Child(root, "Lamps");
            Transform nodes = Child(root, "RouteNodes");
            foreach (Vector2 point in route)
            {
                Transform node = Child(nodes, $"Route Point {nodes.childCount + 1:00}");
                node.position = Ground(terrain, point);
            }

            float length = RouteLength(route);
            float spacing = Mathf.Max(5.5f, length / 165f);
            int station = 0;
            for (float distance = 1.2f; distance < length - 1.2f; distance += spacing)
            {
                SampleRoute(route, distance, out Vector2 point, out Vector2 direction);
                Vector3 position = Ground(terrain, point) + Vector3.up * 0.035f;
                Vector2 sideSample = new Vector2(-direction.y, direction.x) * 3.1f;
                float bankAverage = (Ground(terrain, point + sideSample).y + Ground(terrain, point - sideSample).y) * 0.5f;
                // Road crossings retain an earthen causeway; do not place tall trench supports on it.
                if (bankAverage - position.y < 1.05f)
                {
                    station++;
                    continue;
                }
                Quaternion rotation = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y));
                Transform board = Part(boards, $"Duckboard Panel {station + 1:000}", art.duckboards, art.wood,
                    Vector3.zero, Vector3.one);
                board.SetPositionAndRotation(position, rotation);

                // Short retaining panels leave earth visible and keep the trench from looking factory-built.
                if (station % 3 != 2)
                {
                    Transform panel = Part(walls, $"Timber Support Panel {station + 1:000}", art.retainingPanel,
                        station % 2 == 0 ? art.wood : art.darkWood, Vector3.zero, Vector3.one);
                    panel.SetPositionAndRotation(position - Vector3.up * 0.05f, rotation);
                }

                if (station % 15 == 7)
                {
                    Transform pocket = Child(supplies, $"Supply Pocket {supplies.childCount + 1:00}");
                    pocket.SetPositionAndRotation(position, rotation);
                    float side = supplies.childCount % 2 == 0 ? 1f : -1f;
                    Crate(pocket, "Ammunition Crate", new Vector3(side * 0.78f, 0.31f, 0f),
                        new Vector3(0.62f, 0.62f, 0.8f), art);
                    Part(pocket, "Loose Plank", art.timber, art.darkWood,
                        new Vector3(-side * 0.84f, 0.065f, 0.4f), new Vector3(0.25f, 0.08f, 1.4f),
                        Quaternion.Euler(0f, side * 13f, 0f));
                }

                if (station % 25 == 10 && lamps.childCount < 6)
                {
                    Transform lamp = Child(lamps, $"Trench Lantern {lamps.childCount + 1:00}");
                    lamp.SetPositionAndRotation(position, rotation);
                    Lantern(lamp, new Vector3(1.08f, 0f, 0f), art);
                }
                station++;
            }
        }

        private static void BuildBrokenBridge(Terrain terrain, Transform environment, Art art)
        {
            Transform root = ReplaceChild(environment, "BrokenBridge");
            root.position = new Vector3(RiverCenterX(BridgeZ), RiverSurfaceHeight(BridgeZ) + 2.2f, BridgeZ);
            float tangentX = (RiverCenterX(BridgeZ + 1f) - RiverCenterX(BridgeZ - 1f)) * 0.5f;
            root.rotation = Quaternion.Euler(0f, Mathf.Atan2(tangentX, 1f) * Mathf.Rad2Deg, 0f);
            Transform piers = Child(root, "Piers");
            Transform supports = Child(root, "SupportBeams");
            Transform decks = Child(root, "BrokenDecks");
            Transform rails = Child(root, "BrokenRails");
            Transform bridgeheads = Child(root, "BridgeheadSupplies");

            for (int side = -1; side <= 1; side += 2)
            {
                Transform pier = Child(piers, side < 0 ? "West Stone Pier" : "East Stone Pier");
                pier.localPosition = new Vector3(side * 12.5f, 0f, 0f);
                Vector3 world = pier.position;
                float bottom = Mathf.Min(GroundY(terrain, world) - root.position.y - 0.3f, -1.2f);
                int courses = Mathf.Max(2, Mathf.CeilToInt((-0.55f - bottom) / 0.62f));
                for (int course = 0; course < courses; course++)
                    for (int block = 0; block < 3; block++)
                        Part(pier, $"Foundation Stone {course + 1:00}-{block + 1}", art.stone, art.stoneMaterial,
                            new Vector3((course % 2 == 0 ? -0.09f : 0.09f), bottom + course * 0.62f + 0.28f,
                                (block - 1) * 1.92f), new Vector3(1.9f, 0.57f, 1.85f),
                            Quaternion.Euler(0f, (block - 1) * 1.5f, 0f), true);

                for (int beam = 0; beam < 3; beam++)
                    Part(supports, $"{(side < 0 ? "West" : "East")} Longitudinal Beam {beam + 1}",
                        art.timber, art.darkWood, new Vector3(side * 11.1f, -0.42f, (beam - 1) * 2.1f),
                        new Vector3(15.6f, 0.5f, 0.35f));

                for (int plank = 0; plank < 30; plank++)
                {
                    float x = side * (4.0f + plank * 0.515f);
                    float cant = plank == 0 ? side * 8f : (plank % 9 == 0 ? side * 1.2f : 0f);
                    float width = plank < 3 ? BridgeWidth - 0.3f * (plank % 2) : BridgeWidth;
                    float offset = plank == 0 ? 0.35f : plank == 1 ? -0.2f : 0f;
                    Part(decks, $"{(side < 0 ? "West" : "East")} Deck Board {plank + 1:00}", art.timber,
                        plank % 4 == 0 ? art.darkWood : art.wood,
                        new Vector3(x, plank == 0 ? -0.09f : 0f, offset), new Vector3(0.48f, 0.2f, width),
                        Quaternion.Euler(cant, 0f, plank == 0 ? -side * 5f : 0f), true);
                }

                for (int railing = 0; railing < 5; railing++)
                {
                    float x = side * (6f + railing * 2.95f);
                    for (int edge = -1; edge <= 1; edge += 2)
                    {
                        Part(rails, $"Rail Post {side}-{railing}-{edge}", art.timber, art.darkWood,
                            new Vector3(x, 0.68f, edge * 2.65f), new Vector3(0.16f, 1.4f, 0.16f));
                        if (railing > 0 || edge != side)
                            Part(rails, $"Rail Span {side}-{railing}-{edge}", art.timber, art.wood,
                                new Vector3(x - side * 1.43f, 1.13f, edge * 2.65f),
                                new Vector3(2.88f, 0.16f, 0.13f));
                    }
                }

                Transform head = Child(bridgeheads, side < 0 ? "West Bridgehead" : "East Bridgehead");
                head.localPosition = new Vector3(side * (BridgeSpan * 0.5f + 1.5f), 0f, 0f);
                Vector3 ground = head.position;
                ground.y = GroundY(terrain, ground);
                head.position = ground;
                Crate(head, "Supply Crate 01", new Vector3(0f, 0.6f, -5.3f), new Vector3(1.4f, 1.2f, 1.1f), art);
                Crate(head, "Supply Crate 02", new Vector3(side * 1.8f, 0.42f, -5.5f),
                    new Vector3(1.1f, 0.84f, 0.9f), art);
                Barricade(head, new Vector3(0f, 0f, 5.3f), art);
            }

            Part(supports, "Hanging Fractured Beam", art.timber, art.darkWood,
                new Vector3(-2.9f, -0.84f, 1.8f), new Vector3(4.7f, 0.32f, 0.28f),
                Quaternion.Euler(0f, 8f, -23f));
            Part(supports, "Snapped Diagonal Beam", art.timber, art.wood,
                new Vector3(3.1f, -0.6f, -1.9f), new Vector3(4.3f, 0.28f, 0.3f),
                Quaternion.Euler(0f, -11f, 19f));
        }

        private static void BuildFord(Terrain terrain, Transform environment, Art art)
        {
            Transform river = environment.Find("River");
            if (river == null)
                river = Child(environment, "River");
            Transform root = ReplaceChild(river, "Ford Route");
            root.position = new Vector3(RiverCenterX(FordZ), RiverSurfaceHeight(FordZ), FordZ);
            Transform stones = Child(root, "SteppingStones");
            Transform markers = Child(root, "BankMarkers");
            float width = RiverWidth(FordZ);
            for (int i = 0; i < 11; i++)
            {
                float x = Mathf.Lerp(-width * 0.7f, width * 0.7f, i / 10f);
                Vector3 p = root.TransformPoint(new Vector3(x, 0f, Mathf.Sin(i * 1.7f) * 0.55f));
                float ground = GroundY(terrain, p);
                float height = Mathf.Clamp(root.position.y - ground + 0.08f, 0.4f, 0.85f);
                p.y = ground + height * 0.5f - 0.04f;
                Transform stone = Part(stones, $"Ford Stone {i + 1:00}", art.stone, art.stoneMaterial,
                    Vector3.zero, new Vector3(1.25f + (i % 3) * 0.12f, height, 1.45f),
                    Quaternion.Euler(0f, i * 31f, i % 2 == 0 ? 2f : -2f), true);
                stone.position = p;
            }

            foreach (int side in new[] { -1, 1 })
            {
                Vector3 p = root.TransformPoint(new Vector3(side * width * 0.95f, 0f, 2.2f));
                p.y = GroundY(terrain, p);
                Transform marker = Child(markers, side < 0 ? "West Ford Stakes" : "East Ford Stakes");
                marker.position = p;
                Part(marker, "Tall Marker Stake", art.timber, art.darkWood,
                    new Vector3(0f, 1.15f, 0f), new Vector3(0.16f, 2.5f, 0.16f));
                Part(marker, "Short Marker Stake", art.timber, art.wood,
                    new Vector3(side * 0.9f, 0.7f, 0.35f), new Vector3(0.14f, 1.6f, 0.14f));
                Part(marker, "Direction Crosspiece", art.timber, art.wood,
                    new Vector3(side * 0.2f, 1.8f, 0f), new Vector3(1.2f, 0.22f, 0.08f));
            }
        }

        public static void Validate(Transform environment, List<string> errors)
        {
            if (environment == null)
            {
                errors.Add("Route details cannot validate a missing environment.");
                return;
            }
            Transform trenches = environment.Find("Trenches");
            CheckRenderers(trenches?.Find("Duckboards"), 30, "Trench duckboards", errors);
            CheckRenderers(trenches?.Find("RetainingWalls"), 20, "Trench retaining supports", errors);
            CheckRenderers(trenches?.Find("SupplyRecesses"), 4, "Trench supply recesses", errors);
            CheckRenderers(trenches?.Find("Lamps"), 3, "Trench lanterns", errors);
            Transform nodes = trenches?.Find("RouteNodes");
            if (nodes == null || nodes.childCount < 4)
                errors.Add("Trench route must retain at least four route nodes.");
            Transform boards = trenches?.Find("Duckboards");
            if (boards != null && boards.childCount > 0)
            {
                MeshFilter filter = boards.GetChild(0).GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || filter.sharedMesh.bounds.size.x < 1.8f ||
                    filter.sharedMesh.bounds.size.x > 2.5f)
                    errors.Add("Trench duckboard panel width must fit the approximately 2.4 m trench bottom.");
            }

            Transform bridge = environment.Find("BrokenBridge");
            CheckRenderers(bridge?.Find("BrokenDecks"), 40, "Broken bridge deck boards", errors);
            CheckRenderers(bridge?.Find("Piers"), 6, "Bridge stone piers", errors);
            CheckRenderers(bridge?.Find("SupportBeams"), 6, "Bridge support beams", errors);
            CheckRenderers(bridge?.Find("BrokenRails"), 12, "Bridge broken rails", errors);
            CheckRenderers(bridge?.Find("BridgeheadSupplies"), 8, "Bridgehead supplies", errors);
            Transform piers = bridge?.Find("Piers");
            if (piers == null || piers.childCount != 2)
                errors.Add("Broken bridge requires two foundation piers.");
            if (bridge != null)
            {
                float expectedY = RiverSurfaceHeight(BridgeZ) + 2.2f;
                if (Mathf.Abs(bridge.position.x - RiverCenterX(BridgeZ)) > 0.1f ||
                    Mathf.Abs(bridge.position.z - BridgeZ) > 0.1f || Mathf.Abs(bridge.position.y - expectedY) > 0.1f)
                    errors.Add("Broken bridge is not aligned with the crossing center and deck height.");
                Transform decks = bridge.Find("BrokenDecks");
                if (decks != null)
                {
                    Bounds bounds = RendererBounds(decks);
                    if (bounds.size.x < 32f || bounds.size.x > 45f || bounds.size.z < BridgeWidth)
                        errors.Add("Broken bridge deck dimensions do not match the approximately 38 m crossing span.");
                    if (decks.GetComponentsInChildren<Collider>(true).Length < 40)
                        errors.Add("Broken bridge deck boards require physical colliders.");
                }
            }
            CheckRenderers(environment.Find("River/Ford Route/SteppingStones"), 8, "Ford stepping stones", errors);
            CheckRenderers(environment.Find("River/Ford Route/BankMarkers"), 6, "Ford bank markers", errors);
        }

        private static Art CreateArt(string generatedFolder)
        {
            string folder = generatedFolder + "/RouteDetails";
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(generatedFolder, "RouteDetails");
            Art art = new Art
            {
                timber = SaveMesh(folder + "/Route_ChamferedTimber.asset", CreatePrism(0.06f)),
                stone = SaveMesh(folder + "/Route_RoundedStone.asset", CreatePrism(0.18f)),
                wood = MaterialAsset(folder + "/Route_WeatheredWood.mat", new Color(0.31f, 0.23f, 0.15f), 0.12f),
                darkWood = MaterialAsset(folder + "/Route_DarkTimber.mat", new Color(0.19f, 0.14f, 0.095f), 0.08f),
                metal = MaterialAsset(folder + "/Route_OldIron.mat", new Color(0.12f, 0.13f, 0.12f), 0.28f, 0.55f),
                stoneMaterial = MaterialAsset(folder + "/Route_RiverStone.mat", new Color(0.37f, 0.38f, 0.34f), 0.16f),
                lampGlass = MaterialAsset(folder + "/Route_LanternGlass.mat", new Color(0.85f, 0.56f, 0.2f), 0.35f)
            };
            art.lampGlass.EnableKeyword("_EMISSION");
            art.lampGlass.SetColor("_EmissionColor", new Color(1.3f, 0.64f, 0.16f));
            EditorUtility.SetDirty(art.lampGlass);
            List<Piece> floorPieces = new List<Piece>();
            for (int i = 0; i < 5; i++)
                floorPieces.Add(new Piece(new Vector3(0f, 0f, (i - 2) * 0.245f),
                    new Vector3(2.16f - (i % 2) * 0.08f, 0.075f, 0.215f)));
            floorPieces.Add(new Piece(new Vector3(-0.72f, -0.07f, 0f), new Vector3(0.12f, 0.1f, 1.2f)));
            floorPieces.Add(new Piece(new Vector3(0.72f, -0.07f, 0f), new Vector3(0.12f, 0.1f, 1.2f)));
            art.duckboards = SaveMesh(folder + "/Route_DuckboardPanel.asset", Compound(art.timber, floorPieces));

            List<Piece> wallPieces = new List<Piece>();
            foreach (int side in new[] { -1, 1 })
            {
                wallPieces.Add(new Piece(new Vector3(side * 1.18f, 0.85f, -0.72f), new Vector3(0.16f, 1.9f, 0.16f)));
                wallPieces.Add(new Piece(new Vector3(side * 1.18f, 0.85f, 0.72f), new Vector3(0.16f, 1.9f, 0.16f)));
                for (int row = 0; row < 3; row++)
                    wallPieces.Add(new Piece(new Vector3(side * 1.24f, 0.36f + row * 0.45f, 0f),
                        new Vector3(0.09f, 0.23f, 1.7f)));
            }
            art.retainingPanel = SaveMesh(folder + "/Route_RetainingPanel.asset", Compound(art.timber, wallPieces));
            return art;
        }

        private static void Crate(Transform parent, string name, Vector3 position, Vector3 size, Art art)
        {
            Transform crate = Part(parent, name, art.timber, art.wood, position, size, null, true);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(crate, $"Iron Strap {side}", art.timber, art.metal,
                    new Vector3(side * 0.31f, 0f, 0f), new Vector3(0.075f, 1.025f, 1.025f));
                Part(crate, $"Lid Batten {side}", art.timber, art.darkWood,
                    new Vector3(0f, 0.52f, side * 0.29f), new Vector3(0.96f, 0.06f, 0.12f));
            }
        }

        private static void Lantern(Transform parent, Vector3 position, Art art)
        {
            Part(parent, "Lantern Timber Post", art.timber, art.darkWood,
                position + Vector3.up * 0.88f, new Vector3(0.095f, 1.9f, 0.095f));
            Part(parent, "Lantern Iron Housing", art.timber, art.metal,
                position + new Vector3(-0.13f, 1.48f, 0f), new Vector3(0.28f, 0.37f, 0.26f));
            Part(parent, "Lantern Warm Glass", art.timber, art.lampGlass,
                position + new Vector3(-0.13f, 1.48f, -0.138f), new Vector3(0.2f, 0.25f, 0.025f));
            Transform lightRoot = Child(parent, "Lantern Point Light");
            lightRoot.localPosition = position + new Vector3(-0.2f, 1.48f, -0.2f);
            Light light = lightRoot.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.7f, 0.38f);
            light.intensity = 0.75f;
            light.range = 4.5f;
            light.shadows = LightShadows.None;
        }

        private static void Barricade(Transform parent, Vector3 position, Art art)
        {
            Transform root = Child(parent, "Bridgehead Timber Barricade");
            root.localPosition = position;
            for (int side = -1; side <= 1; side += 2)
                Part(root, $"Cross Brace {side}", art.timber, art.darkWood,
                    new Vector3(0f, 0.9f, side * 0.23f), new Vector3(2.8f, 0.22f, 0.22f),
                    Quaternion.Euler(0f, 0f, side * 35f), true);
            Part(root, "Upper Timber Rail", art.timber, art.wood,
                new Vector3(0f, 1.35f, 0f), new Vector3(3.3f, 0.22f, 0.2f), null, true);
        }

        private static Transform Part(Transform parent, string name, Mesh mesh, Material material,
            Vector3 position, Vector3 scale, Quaternion? rotation = null, bool solid = false)
        {
            Transform root = Child(parent, name);
            root.localPosition = position;
            root.localRotation = rotation ?? Quaternion.identity;
            root.localScale = scale;
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = root.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            if (solid)
            {
                BoxCollider collider = root.gameObject.AddComponent<BoxCollider>();
                collider.center = mesh.bounds.center;
                collider.size = mesh.bounds.size;
            }
            GameObjectUtility.SetStaticEditorFlags(root.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            return root;
        }

        private static Mesh CreatePrism(float bevel)
        {
            Vector2[] ring =
            {
                new Vector2(-0.5f + bevel, -0.5f), new Vector2(0.5f - bevel, -0.5f),
                new Vector2(0.5f, -0.5f + bevel), new Vector2(0.5f, 0.5f - bevel),
                new Vector2(0.5f - bevel, 0.5f), new Vector2(-0.5f + bevel, 0.5f),
                new Vector2(-0.5f, 0.5f - bevel), new Vector2(-0.5f, -0.5f + bevel)
            };
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            for (int side = 0; side < 8; side++)
            {
                int next = (side + 1) % 8;
                int index = vertices.Count;
                vertices.Add(new Vector3(-0.5f, ring[side].x, ring[side].y));
                vertices.Add(new Vector3(0.5f, ring[side].x, ring[side].y));
                vertices.Add(new Vector3(-0.5f, ring[next].x, ring[next].y));
                vertices.Add(new Vector3(0.5f, ring[next].x, ring[next].y));
                uvs.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one });
                triangles.AddRange(new[] { index, index + 2, index + 1, index + 1, index + 2, index + 3 });
            }
            for (int end = -1; end <= 1; end += 2)
            {
                int center = vertices.Count;
                vertices.Add(new Vector3(end * 0.5f, 0f, 0f));
                uvs.Add(Vector2.one * 0.5f);
                for (int i = 0; i < 8; i++)
                {
                    vertices.Add(new Vector3(end * 0.5f, ring[i].x, ring[i].y));
                    uvs.Add(ring[i] + Vector2.one * 0.5f);
                }
                for (int i = 0; i < 8; i++)
                {
                    triangles.Add(center);
                    triangles.Add(center + 1 + (end < 0 ? (i + 1) % 8 : i));
                    triangles.Add(center + 1 + (end < 0 ? i : (i + 1) % 8));
                }
            }
            Mesh mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh Compound(Mesh source, List<Piece> pieces)
        {
            CombineInstance[] instances = new CombineInstance[pieces.Count];
            for (int i = 0; i < pieces.Count; i++)
                instances[i] = new CombineInstance
                {
                    mesh = source,
                    transform = Matrix4x4.TRS(pieces[i].position, pieces[i].rotation, pieces[i].scale)
                };
            Mesh mesh = new Mesh();
            mesh.CombineMeshes(instances, true, true, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh SaveMesh(string path, Mesh source)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            source.name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(source, path);
                return source;
            }
            EditorUtility.CopySerialized(source, existing);
            UnityEngine.Object.DestroyImmediate(source);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Material MaterialAsset(string path, Color color, float smoothness, float metallic = 0f)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    throw new InvalidOperationException("URP Lit is required for battlefield route details.");
                material = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }
            material.enableInstancing = true;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Transform ReplaceChild(Transform parent, string name)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
                UnityEngine.Object.DestroyImmediate(existing.gameObject);
            return Child(parent, name);
        }

        private static Transform Child(Transform parent, string name)
        {
            GameObject root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, parent.gameObject.scene);
            root.transform.SetParent(parent, false);
            return root.transform;
        }

        private static float RouteLength(Vector2[] route)
        {
            float length = 0f;
            for (int i = 1; i < route.Length; i++)
                length += Vector2.Distance(route[i - 1], route[i]);
            return length;
        }

        private static void SampleRoute(Vector2[] route, float distance, out Vector2 point, out Vector2 direction)
        {
            for (int i = 1; i < route.Length; i++)
            {
                Vector2 segment = route[i] - route[i - 1];
                float length = segment.magnitude;
                if (distance <= length || i == route.Length - 1)
                {
                    direction = segment.sqrMagnitude > 0.001f ? segment.normalized : Vector2.up;
                    point = Vector2.Lerp(route[i - 1], route[i], length > 0.001f ? distance / length : 0f);
                    return;
                }
                distance -= length;
            }
            point = route[0];
            direction = Vector2.up;
        }

        private static Vector3 Ground(Terrain terrain, Vector2 point)
        {
            Vector3 world = new Vector3(point.x, 0f, point.y);
            world.y = GroundY(terrain, world);
            return world;
        }

        private static float GroundY(Terrain terrain, Vector3 world)
        {
            return terrain.SampleHeight(world) + terrain.transform.position.y;
        }

        private static float RiverCenterX(float z)
        {
            return 225f + Mathf.Sin((z + 110f) * 0.0075f) * 72f + Mathf.Sin(z * 0.019f) * 20f;
        }

        private static float RiverWidth(float z)
        {
            return 16f + (Mathf.Sin(z * 0.012f + 1.4f) * 0.5f + 0.5f) * 5f;
        }

        private static float RiverSurfaceHeight(float z)
        {
            return Mathf.Lerp(7f, 17f, Mathf.InverseLerp(-700f, 700f, z));
        }

        private static void CheckRenderers(Transform root, int minimum, string label, List<string> errors)
        {
            if (root == null || root.GetComponentsInChildren<MeshRenderer>(true).Length < minimum)
                errors.Add($"{label} require at least {minimum} actual MeshRenderers.");
        }

        private static Bounds RendererBounds(Transform root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(root.position, Vector3.zero);
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }
    }
}
#endif
