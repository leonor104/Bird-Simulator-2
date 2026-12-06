using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds the forest level: noise terrain, scattered forest prefabs, the bird, hawks, sticks and the nest.
// Run it from Tools > Bird Simulator > Build Game Scene. It can be run again any time, it rebuilds the "World" object.
public static class WorldBuilder
{
    const string ScenePath = "Assets/Scenes/Forest.unity";
    const string StartScenePath = "Assets/Scenes/SampleScene.unity";
    const string GenFolder = "Assets/WorldData";

    const int Seed = 1337;
    const float TerrainSize = 400f;
    const float TerrainHeight = 50f;

    const int SticksNeeded = 12;
    const int SticksInWorld = 16;

    enum Kind { Skip, Tree, Decor, Cover }

    class Item
    {
        public GameObject prefab;
        public Bounds bounds;
        public Kind kind;
    }

    class BirdLook
    {
        public Material body, belly, wing, beak, eye;
    }

    // ---------------------------------------------------------------- menu

    [MenuItem("Tools/Bird Simulator/Build Game Scene")]
    public static void BuildScene()
    {
        EnsureFolder(GenFolder);
        EnsureFolder(GenFolder + "/Textures");
        EnsureFolder(GenFolder + "/Materials");

        if (!File.Exists(ScenePath))
            AssetDatabase.CopyAsset(StartScenePath, ScenePath);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GameObject oldWorld = GameObject.Find("World");
        if (oldWorld != null) Object.DestroyImmediate(oldWorld);

        var rng = new System.Random(Seed);
        Transform world = new GameObject("World").transform;

        int converted = ConvertPackMaterials();
        List<Item> items = CollectPackItems();
        bool usingPack = items.Count > 0;

        GameObject templateRoot = null;
        if (!usingPack)
        {
            templateRoot = new GameObject("Templates");
            items = MakePlaceholderItems(templateRoot.transform);
        }

        Terrain terrain = BuildTerrain(world, rng);

        Transform forest = new GameObject("Forest").transform;
        forest.SetParent(world, false);

        var trees = items.FindAll(i => i.kind == Kind.Tree);
        var decor = items.FindAll(i => i.kind == Kind.Decor);
        var cover = items.FindAll(i => i.kind == Kind.Cover);

        int nTrees = Scatter(trees, forest, terrain, rng, 650, 0.8f, 1.35f, 28f, 5f, 0.30f, 0.60f, 22f);
        int nDecor = Scatter(decor, forest, terrain, rng, 90, 0.8f, 1.3f, 35f, 3f, 0.25f, 0.55f, 14f);
        int nCover = Scatter(cover, forest, terrain, rng, 700, 0.8f, 1.4f, 38f, 8f, 0.30f, 0.60f, 8f);

        if (templateRoot != null) Object.DestroyImmediate(templateRoot);
        Physics.SyncTransforms();

        SetupLighting();

        Material stickMat = MakeMaterial("Stick", new Color(0.45f, 0.3f, 0.16f), 0.1f, new Color(0.9f, 0.6f, 0.2f) * 0.35f);
        Material nestMat = MakeMaterial("NestTwig", new Color(0.42f, 0.29f, 0.17f), 0.05f, null);

        Nest nest = BuildNest(world, terrain, nestMat);
        BuildSticks(world, terrain, rng, stickMat);
        BirdController bird = BuildBird(world, terrain, nest, stickMat);
        BuildHawks(world, terrain, bird, nest);

        var gmObject = new GameObject("GameManager");
        gmObject.transform.SetParent(world, false);
        gmObject.AddComponent<GameManager>().sticksNeeded = SticksNeeded;
        gmObject.AddComponent<Hud>();

        SetupCamera(bird);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = bird.gameObject;

        Debug.Log("World built. " + (usingPack ? "Using forest pack prefabs" : "Forest pack not found, used placeholder shapes")
            + " | trees " + nTrees + ", decor " + nDecor + ", ground cover " + nCover
            + (converted > 0 ? " | converted " + converted + " materials to URP" : ""));
    }

    [MenuItem("Tools/Bird Simulator/Convert Forest Materials to URP")]
    public static void ConvertMenu()
    {
        int n = ConvertPackMaterials();
        Debug.Log("Converted " + n + " materials to URP/Lit");
    }

    // ---------------------------------------------------------------- forest pack

    static bool IsPackPath(string path)
    {
        string p = path.ToLowerInvariant();
        if (p.StartsWith("assets/generated") || p.StartsWith("assets/tutorialinfo") || p.StartsWith("assets/settings")) return false;
        return p.Contains("forest") || p.Contains("environment");
    }

    static List<Item> CollectPackItems()
    {
        var result = new List<Item>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!IsPackPath(path)) continue;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) continue;
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);

            Kind kind = Classify(prefab.name, b);
            if (kind == Kind.Skip) continue;
            result.Add(new Item { prefab = prefab, bounds = b, kind = kind });
        }
        return result;
    }

    static Kind Classify(string name, Bounds b)
    {
        string n = name.ToLowerInvariant();

        if (Regex.IsMatch(n, @"lod\s*[1-9]")) return Kind.Skip;
        if (HasAny(n, "terrain", "water", "skybox", "house", "cabin", "fence", "bridge", "building", "tent", "cloud"))
            return Kind.Skip;

        bool isLog = Regex.IsMatch(n, @"(^|[^a-z])log([^a-z]|$)");
        if (isLog || HasAny(n, "stump", "rock", "stone", "boulder", "cliff", "branch", "twig")) return Kind.Decor;
        if (HasAny(n, "tree", "pine", "spruce", "birch", "oak", "beech", "aspen", "conifer")) return Kind.Tree;
        if (HasAny(n, "bush", "grass", "fern", "flower", "plant", "shrub", "mushroom", "clover", "weed", "moss", "ivy", "leaf", "leaves"))
            return Kind.Cover;

        // name didn't tell us anything, go by size
        if (b.size.y > 6f) return Kind.Tree;
        if (b.size.y > 1.2f && Mathf.Max(b.size.x, b.size.z) > 1.2f) return Kind.Decor;
        return Kind.Cover;
    }

    static bool HasAny(string s, params string[] words)
    {
        foreach (string w in words)
            if (s.Contains(w)) return true;
        return false;
    }

    // The sample pack is made for the built-in pipeline, so its materials go pink in URP until they are converted.
    static int ConvertPackMaterials()
    {
        int count = 0;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) return 0;

        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!IsPackPath(path)) continue;

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || !NeedsConversion(mat.shader)) continue;

            ToLit(mat, lit);
            count++;
        }

        if (count > 0) AssetDatabase.SaveAssets();
        return count;
    }

    static bool NeedsConversion(Shader s)
    {
        if (s == null) return true;
        string n = s.name;
        if (n.Contains("SpeedTree")) return false;
        return n == "Standard" || n == "Standard (Specular setup)" || n.StartsWith("Legacy Shaders/")
            || n.StartsWith("Nature/") || n.StartsWith("Mobile/") || n.StartsWith("Hidden/InternalErrorShader")
            || n.StartsWith("Diffuse");
    }

    static void ToLit(Material m, Shader lit)
    {
        string oldShader = m.shader != null ? m.shader.name : "";

        Texture main = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
        Texture bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
        Color color = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        float smooth = m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0.15f;
        float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
        float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;

        string matName = m.name.ToLowerInvariant();
        bool cutout = oldShader.Contains("Cutout") || oldShader.Contains("Leaves") || oldShader.Contains("Foliage")
            || m.renderQueue == 2450 || m.GetTag("RenderType", false, "") == "TransparentCutout"
            || (m.HasProperty("_Mode") && Mathf.Approximately(m.GetFloat("_Mode"), 1f))
            || HasAny(matName, "leaf", "leaves", "grass", "fern", "foliage", "plant", "flower", "needle", "bush", "branch");

        m.shader = lit;
        m.SetTexture("_BaseMap", main);
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);

        if (bump != null)
        {
            m.SetTexture("_BumpMap", bump);
            m.EnableKeyword("_NORMALMAP");
        }

        if (cutout)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", cutoff);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = 2450;
        }

        EditorUtility.SetDirty(m);
    }

    // ---------------------------------------------------------------- terrain

    static Terrain BuildTerrain(Transform parent, System.Random rng)
    {
        float ox = 40f + (float)rng.NextDouble() * 60f;
        float oy = 40f + (float)rng.NextDouble() * 60f;

        var data = new TerrainData();
        data.heightmapResolution = 513;
        data.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);

        int res = data.heightmapResolution;
        float[,] heights = new float[res, res];
        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float nx = x / (res - 1f);
                float ny = y / (res - 1f);

                // rolling hills from a few layers of noise
                float e = Mathf.Clamp01((Fbm(nx * 2.2f + ox, ny * 2.2f + oy, 5) - 0.5f) * 1.7f + 0.5f);
                float h = 0.16f + e * 0.30f;

                float dx = nx - 0.5f;
                float dy = ny - 0.5f;
                float fromCenter = Mathf.Sqrt(dx * dx + dy * dy);

                // a ring of higher hills around the edge of the map
                h += Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1.05f, fromCenter * 2f)) * 0.45f;

                // flat clearing for the nest
                float flat = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 38f, fromCenter * TerrainSize));
                h = Mathf.Lerp(h, 0.30f, flat);

                heights[y, x] = Mathf.Clamp01(h);
            }
        }
        data.SetHeights(0, 0, heights);

        data.terrainLayers = MakeTerrainLayers();
        data.alphamapResolution = 512;
        int ares = data.alphamapResolution;
        float[,,] alpha = new float[ares, ares, 2];
        for (int y = 0; y < ares; y++)
        {
            for (int x = 0; x < ares; x++)
            {
                float nx = x / (ares - 1f);
                float ny = y / (ares - 1f);

                float dirt = Mathf.InverseLerp(18f, 35f, data.GetSteepness(nx, ny));
                float patches = Mathf.PerlinNoise(nx * 14f + ox, ny * 14f + oy);
                dirt = Mathf.Max(dirt, Mathf.InverseLerp(0.62f, 0.8f, patches) * 0.8f);

                float mx = (nx - 0.5f) * TerrainSize;
                float my = (ny - 0.5f) * TerrainSize;
                dirt = Mathf.Max(dirt, 1f - Mathf.InverseLerp(4f, 9f, Mathf.Sqrt(mx * mx + my * my)));

                alpha[y, x, 0] = 1f - dirt;
                alpha[y, x, 1] = dirt;
            }
        }
        data.SetAlphamaps(0, 0, alpha);

        string dataPath = GenFolder + "/ForestTerrain.asset";
        AssetDatabase.DeleteAsset(dataPath);
        AssetDatabase.CreateAsset(data, dataPath);

        GameObject go = Terrain.CreateTerrainGameObject(data);
        go.name = "ForestTerrain";
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(-TerrainSize / 2f, 0f, -TerrainSize / 2f);

        var terrain = go.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        return terrain;
    }

    static float Fbm(float x, float y, int octaves)
    {
        float sum = 0f, amp = 1f, freq = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += Mathf.PerlinNoise(x * freq, y * freq) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2f;
        }
        return sum / norm;
    }

    static TerrainLayer[] MakeTerrainLayers()
    {
        // use the pack's own terrain layers if it has some
        TerrainLayer packGrass = null;
        TerrainLayer packDirt = null;
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainLayer", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!IsPackPath(path)) continue;

            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null) continue;

            string n = layer.name.ToLowerInvariant();
            if (packGrass == null && HasAny(n, "grass", "moss", "leaf", "leaves", "forest")) packGrass = layer;
            else if (packDirt == null && HasAny(n, "dirt", "ground", "soil", "mud", "path", "sand")) packDirt = layer;
        }

        if (packGrass == null)
            packGrass = MakeLayer("Grass", new Color(0.18f, 0.34f, 0.12f), new Color(0.32f, 0.5f, 0.2f), 11);
        if (packDirt == null)
            packDirt = MakeLayer("Dirt", new Color(0.28f, 0.2f, 0.12f), new Color(0.42f, 0.32f, 0.2f), 23);

        return new[] { packGrass, packDirt };
    }

    static TerrainLayer MakeLayer(string name, Color a, Color b, int seed)
    {
        Texture2D tex = MakeTexture(name, a, b, seed);
        var layer = new TerrainLayer();
        layer.name = name;
        layer.diffuseTexture = tex;
        layer.tileSize = new Vector2(10f, 10f);

        string path = GenFolder + "/" + name + ".terrainlayer";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(layer, path);
        return layer;
    }

    // a small texture that tiles cleanly, built from sine waves with whole-number frequencies
    static Texture2D MakeTexture(string name, Color a, Color b, int seed)
    {
        const int size = 256;
        var rnd = new System.Random(seed);

        const int terms = 10;
        var fu = new int[terms];
        var fv = new int[terms];
        var pu = new float[terms];
        var pv = new float[terms];
        var amp = new float[terms];
        float total = 0f;
        for (int t = 0; t < terms; t++)
        {
            fu[t] = rnd.Next(2, 12);
            fv[t] = rnd.Next(2, 12);
            pu[t] = (float)rnd.NextDouble();
            pv[t] = (float)rnd.NextDouble();
            amp[t] = 1f / (1f + (fu[t] + fv[t]) * 0.25f);
            total += amp[t];
        }

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float v = y / (float)size;
                float value = 0f;
                for (int t = 0; t < terms; t++)
                    value += amp[t] * Mathf.Sin(2f * Mathf.PI * (fu[t] * u + pu[t])) * Mathf.Sin(2f * Mathf.PI * (fv[t] * v + pv[t]));
                value = 0.5f + 0.5f * (value / total) * 2.2f;
                value += ((float)rnd.NextDouble() - 0.5f) * 0.12f;
                pixels[y * size + x] = Color.Lerp(a, b, Mathf.Clamp01(value));
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();

        string path = GenFolder + "/Textures/" + name + ".png";
        File.WriteAllBytes(Path.Combine(Directory.GetParent(Application.dataPath).FullName, path), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------------------------------------------------------------- scattering

    // Drops copies of the given prefabs around the terrain. A noise map decides where the forest is thick
    // and where there are glades, so it doesn't look like a grid of random dots.
    static int Scatter(List<Item> items, Transform parent, Terrain terrain, System.Random rng, int count,
        float minScale, float maxScale, float maxSlope, float noiseFreq, float noiseLow, float noiseHigh, float clearRadius)
    {
        if (items.Count == 0) return 0;

        float half = TerrainSize / 2f;
        float ox = (float)rng.NextDouble() * 100f;
        float oz = (float)rng.NextDouble() * 100f;

        int placed = 0;
        for (int attempt = 0; attempt < count * 12 && placed < count; attempt++)
        {
            float x = Mathf.Lerp(-half + 10f, half - 10f, (float)rng.NextDouble());
            float z = Mathf.Lerp(-half + 10f, half - 10f, (float)rng.NextDouble());
            if (Mathf.Sqrt(x * x + z * z) < clearRadius) continue;

            float nx = (x + half) / TerrainSize;
            float nz = (z + half) / TerrainSize;

            float n = Mathf.PerlinNoise(nx * noiseFreq + ox, nz * noiseFreq + oz);
            float chance = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(noiseLow, noiseHigh, n));
            if (rng.NextDouble() > chance) continue;
            if (terrain.terrainData.GetSteepness(nx, nz) > maxSlope) continue;

            float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
            Item item = items[rng.Next(items.Count)];

            GameObject go = Spawn(item.prefab, parent);
            go.transform.position = new Vector3(x, y, z);
            go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            go.transform.localScale *= Mathf.Lerp(minScale, maxScale, (float)rng.NextDouble());

            AddCollider(go, item);
            placed++;
        }
        return placed;
    }

    static GameObject Spawn(GameObject prefab, Transform parent)
    {
        if (PrefabUtility.IsPartOfPrefabAsset(prefab))
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);

        GameObject copy = Object.Instantiate(prefab, parent);
        copy.name = prefab.name;
        return copy;
    }

    // Most sample trees don't come with colliders, so give them a trunk the bird can bump into
    static void AddCollider(GameObject go, Item item)
    {
        if (go.GetComponentInChildren<Collider>() != null) return;
        Bounds b = item.bounds;

        if (item.kind == Kind.Tree)
        {
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 1;
            c.radius = Mathf.Clamp(Mathf.Min(b.extents.x, b.extents.z) * 0.15f, 0.25f, 0.8f);
            c.height = Mathf.Max(b.size.y, c.radius * 2f);
            c.center = new Vector3(0f, b.center.y, 0f);
        }
        else if (item.kind == Kind.Decor && b.size.y > 0.5f && Mathf.Max(b.size.x, b.size.z) > 0.8f)
        {
            var c = go.AddComponent<BoxCollider>();
            c.center = b.center;
            c.size = b.size;
        }
    }

    // plain shapes used when the forest pack isn't in the project yet
    static List<Item> MakePlaceholderItems(Transform holder)
    {
        Material bark = MakeMaterial("PlaceholderBark", new Color(0.3f, 0.2f, 0.12f), 0.1f, null);
        Material leaves = MakeMaterial("PlaceholderLeaves", new Color(0.12f, 0.35f, 0.12f), 0.1f, null);
        Material stone = MakeMaterial("PlaceholderStone", new Color(0.45f, 0.45f, 0.45f), 0.15f, null);
        Material bush = MakeMaterial("PlaceholderBush", new Color(0.2f, 0.42f, 0.15f), 0.1f, null);

        var list = new List<Item>();

        var tree = new GameObject("PlaceholderTree");
        tree.transform.SetParent(holder, false);
        Part(tree.transform, PrimitiveType.Cylinder, "Trunk", new Vector3(0f, 3f, 0f), new Vector3(0.55f, 3f, 0.55f), Vector3.zero, bark);
        Part(tree.transform, PrimitiveType.Sphere, "CrownLow", new Vector3(0f, 7.5f, 0f), new Vector3(4.8f, 5f, 4.8f), Vector3.zero, leaves);
        Part(tree.transform, PrimitiveType.Sphere, "CrownTop", new Vector3(0f, 10.3f, 0f), new Vector3(3.2f, 3.5f, 3.2f), Vector3.zero, leaves);
        list.Add(new Item { prefab = tree, bounds = new Bounds(new Vector3(0f, 6f, 0f), new Vector3(4.8f, 12f, 4.8f)), kind = Kind.Tree });

        var rock = new GameObject("PlaceholderRock");
        rock.transform.SetParent(holder, false);
        Part(rock.transform, PrimitiveType.Sphere, "Rock", new Vector3(0f, 0.5f, 0f), new Vector3(2.2f, 1.4f, 1.8f), Vector3.zero, stone);
        list.Add(new Item { prefab = rock, bounds = new Bounds(new Vector3(0f, 0.6f, 0f), new Vector3(2.2f, 1.2f, 1.8f)), kind = Kind.Decor });

        var shrub = new GameObject("PlaceholderBush");
        shrub.transform.SetParent(holder, false);
        Part(shrub.transform, PrimitiveType.Sphere, "Bush", new Vector3(0f, 0.4f, 0f), new Vector3(1.5f, 1f, 1.5f), Vector3.zero, bush);
        list.Add(new Item { prefab = shrub, bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(1.5f, 1f, 1.5f)), kind = Kind.Cover });

        return list;
    }

    // ---------------------------------------------------------------- lighting and camera

    static void SetupLighting()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0045f;
        RenderSettings.fogColor = new Color(0.64f, 0.75f, 0.8f);

        Light sun = Object.FindFirstObjectByType<Light>();
        if (sun != null && sun.type == LightType.Directional)
        {
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            sun.color = new Color(1f, 0.95f, 0.84f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft;
        }
    }

    static void SetupCamera(BirdController bird)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        cam.fieldOfView = 70f;
        cam.farClipPlane = 800f;
        cam.transform.position = bird.transform.position - bird.transform.forward * 5.5f + Vector3.up * 2f;
        cam.transform.LookAt(bird.transform.position);

        var follow = cam.GetComponent<FollowCamera>();
        if (follow == null) follow = cam.gameObject.AddComponent<FollowCamera>();
        follow.target = bird.transform;
        bird.cam = cam.transform;
    }

    // ---------------------------------------------------------------- nest, sticks, bird, hawks

    static Nest BuildNest(Transform parent, Terrain terrain, Material twigMat)
    {
        var go = new GameObject("Nest");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0f, GroundY(terrain, 0f, 0f), 0f);

        Material bed = MakeMaterial("NestBed", new Color(0.25f, 0.18f, 0.1f), 0.05f, null);
        Part(go.transform, PrimitiveType.Cylinder, "Bed", new Vector3(0f, 0.04f, 0f), new Vector3(3.2f, 0.04f, 3.2f), Vector3.zero, bed);

        var nest = go.AddComponent<Nest>();
        nest.twigMaterial = twigMat;
        return nest;
    }

    static void BuildSticks(Transform parent, Terrain terrain, System.Random rng, Material mat)
    {
        var holder = new GameObject("Sticks").transform;
        holder.SetParent(parent, false);

        var spots = new List<Vector3>();
        for (int i = 0; i < SticksInWorld; i++)
        {
            for (int attempt = 0; attempt < 80; attempt++)
            {
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(28f, 170f, Mathf.Sqrt((float)rng.NextDouble()));
                float x = Mathf.Cos(angle) * dist;
                float z = Mathf.Sin(angle) * dist;
                Vector3 p = new Vector3(x, GroundY(terrain, x, z) + 0.7f, z);

                if (Physics.CheckSphere(p, 0.5f)) continue;

                bool tooClose = false;
                foreach (Vector3 other in spots)
                {
                    if ((other - p).sqrMagnitude < 18f * 18f)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                spots.Add(p);
                MakeStick(holder, p, (float)rng.NextDouble() * 360f, mat);
                break;
            }
        }
    }

    static void MakeStick(Transform parent, Vector3 position, float yaw, Material mat)
    {
        var root = new GameObject("Stick");
        root.transform.SetParent(parent, false);
        root.transform.position = position;
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        Part(root.transform, PrimitiveType.Cylinder, "Branch", Vector3.zero, new Vector3(0.07f, 0.5f, 0.07f), new Vector3(0f, 0f, 90f), mat);
        Part(root.transform, PrimitiveType.Cylinder, "Twig", new Vector3(0.14f, 0.09f, 0f), new Vector3(0.04f, 0.2f, 0.04f), new Vector3(0f, 0f, 50f), mat);

        var trigger = root.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 0.8f;

        root.AddComponent<Stick>();
    }

    static BirdController BuildBird(Transform parent, Terrain terrain, Nest nest, Material stickMat)
    {
        var root = new GameObject("Bird");
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(0f, GroundY(terrain, 0f, -9f) + 3f, -9f);
        root.tag = "Player";

        var cc = root.AddComponent<CharacterController>();
        cc.radius = 0.35f;
        cc.height = 0.9f;
        cc.center = Vector3.zero;

        var look = new BirdLook
        {
            body = MakeMaterial("BirdBlue", new Color(0.25f, 0.5f, 0.85f), 0.3f, null),
            belly = MakeMaterial("BirdBelly", new Color(0.95f, 0.9f, 0.8f), 0.2f, null),
            wing = MakeMaterial("BirdWing", new Color(0.15f, 0.3f, 0.6f), 0.3f, null),
            beak = MakeMaterial("BirdBeak", new Color(1f, 0.6f, 0.15f), 0.3f, null),
            eye = MakeMaterial("BirdEye", new Color(0.03f, 0.03f, 0.03f), 0.8f, null)
        };

        WingFlap flap;
        Transform model = BuildBirdModel(root.transform, look, out flap);
        model.localScale = Vector3.one * 1.3f;

        // sticks hanging from the feet, shown one by one as the bird picks them up
        var slots = new Transform[3];
        for (int i = 0; i < slots.Length; i++)
        {
            GameObject s = Part(model, PrimitiveType.Cylinder, "Carried" + i, new Vector3((i - 1) * 0.08f, -0.21f, 0.1f),
                new Vector3(0.035f, 0.18f, 0.035f), new Vector3(90f, 0f, 0f), stickMat);
            s.SetActive(false);
            slots[i] = s.transform;
        }

        var bird = root.AddComponent<BirdController>();
        bird.model = model;
        bird.wings = flap;
        bird.nest = nest;
        bird.carrySlots = slots;
        bird.maxCarry = slots.Length;
        return bird;
    }

    static void BuildHawks(Transform parent, Terrain terrain, BirdController bird, Nest nest)
    {
        var look = new BirdLook
        {
            body = MakeMaterial("HawkBrown", new Color(0.25f, 0.16f, 0.1f), 0.2f, null),
            belly = MakeMaterial("HawkBelly", new Color(0.8f, 0.72f, 0.6f), 0.2f, null),
            wing = MakeMaterial("HawkWing", new Color(0.18f, 0.11f, 0.07f), 0.2f, null),
            beak = MakeMaterial("HawkBeak", new Color(0.9f, 0.75f, 0.2f), 0.3f, null),
            eye = MakeMaterial("HawkEye", new Color(0.9f, 0.7f, 0.1f), 0.6f, null)
        };

        Vector2[] homes = { new Vector2(-105f, 80f), new Vector2(110f, -75f) };
        for (int i = 0; i < homes.Length; i++)
        {
            var root = new GameObject("Hawk" + (i + 1));
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(homes[i].x, GroundY(terrain, homes[i].x, homes[i].y) + 20f, homes[i].y);
            root.transform.localScale = Vector3.one * 2.4f;

            WingFlap flap;
            Transform model = BuildBirdModel(root.transform, look, out flap);

            var hawk = root.AddComponent<Hawk>();
            hawk.prey = bird;
            hawk.nest = nest;
            hawk.model = model;
            hawk.wings = flap;
        }
    }

    // the bird faces +Z; wings hang off two pivots so they can be rotated to flap
    static Transform BuildBirdModel(Transform parent, BirdLook look, out WingFlap flap)
    {
        Transform model = new GameObject("Model").transform;
        model.SetParent(parent, false);

        Part(model, PrimitiveType.Sphere, "Body", Vector3.zero, new Vector3(0.42f, 0.36f, 0.75f), Vector3.zero, look.body);
        Part(model, PrimitiveType.Sphere, "Belly", new Vector3(0f, -0.07f, 0.06f), new Vector3(0.34f, 0.24f, 0.6f), Vector3.zero, look.belly);
        Part(model, PrimitiveType.Sphere, "Head", new Vector3(0f, 0.14f, 0.36f), new Vector3(0.3f, 0.28f, 0.3f), Vector3.zero, look.body);
        Part(model, PrimitiveType.Capsule, "Beak", new Vector3(0f, 0.12f, 0.55f), new Vector3(0.07f, 0.09f, 0.07f), new Vector3(90f, 0f, 0f), look.beak);
        Part(model, PrimitiveType.Sphere, "EyeL", new Vector3(-0.1f, 0.2f, 0.46f), Vector3.one * 0.06f, Vector3.zero, look.eye);
        Part(model, PrimitiveType.Sphere, "EyeR", new Vector3(0.1f, 0.2f, 0.46f), Vector3.one * 0.06f, Vector3.zero, look.eye);
        Part(model, PrimitiveType.Sphere, "Tail", new Vector3(0f, 0.02f, -0.52f), new Vector3(0.24f, 0.04f, 0.5f), new Vector3(-8f, 0f, 0f), look.wing);

        Transform left = new GameObject("WingL").transform;
        left.SetParent(model, false);
        left.localPosition = new Vector3(-0.18f, 0.08f, 0.05f);
        Part(left, PrimitiveType.Sphere, "Wing", new Vector3(-0.45f, 0f, -0.02f), new Vector3(0.95f, 0.045f, 0.42f), Vector3.zero, look.wing);

        Transform right = new GameObject("WingR").transform;
        right.SetParent(model, false);
        right.localPosition = new Vector3(0.18f, 0.08f, 0.05f);
        Part(right, PrimitiveType.Sphere, "Wing", new Vector3(0.45f, 0f, -0.02f), new Vector3(0.95f, 0.045f, 0.42f), Vector3.zero, look.wing);

        flap = model.gameObject.AddComponent<WingFlap>();
        flap.leftWing = left;
        flap.rightWing = right;
        return model;
    }

    // ---------------------------------------------------------------- helpers

    static float GroundY(Terrain terrain, float x, float z)
    {
        return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
    }

    static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material MakeMaterial(string name, Color color, float smoothness, Color? emission)
    {
        string path = GenFolder + "/Materials/" + name + ".mat";
        AssetDatabase.DeleteAsset(path);

        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.name = name;
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
        }

        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
