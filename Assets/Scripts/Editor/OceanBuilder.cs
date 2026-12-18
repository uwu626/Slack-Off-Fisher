// SOF Ocean builder (Editor only)
// Menu: SOF > Build Ocean
// Builds a cheap two-part sea for Quest (Built-in RP, Standard shader):
//   Water_Near : transparent square around the island (you can see the seabed)
//   Water_Far  : opaque square ring out to the horizon (no overdraw cost)
// Re-running the menu rebuilds everything with the values below.

using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;

public static class OceanBuilder
{
    const float SeaLevel   = 6f;        // world Y of the water surface
    const float NearSize   = 140f;    // transparent square, metres (centred on the island)
    const float FarSize    = 2000f;   // opaque ring outer size, metres
    const float NearAlpha  = 0.6f;    // 0 = invisible, 1 = solid
    static readonly Vector3 Center = new Vector3(0f, 0f, 0f);
    static readonly Color WaterColor = new Color(0.29f, 0.61f, 0.90f, 1f); // from TropicalEnvironmentLite_Water

    // Far (opaque) colour is tuned to look like the near water seen over the Seabed, so there is no visible seam
    static readonly Color FarColor = new Color(0.40f, 0.525f, 0.73f, 1f);

    const string Folder = "Assets/Material/Ocean";

    [MenuItem("SOF/Build Ocean")]
    public static void Build()
    {
        // Project uses the Built-in render pipeline -> Standard shader
        var shader = Shader.Find("Standard");
        if (shader == null) { Debug.LogError("[Ocean] Standard shader not found."); return; }

        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Material", "Ocean");

        var near = GetOrCreateMat(Folder + "/SOF_Water_Near.mat", shader);
        SetupTransparent(near, new Color(WaterColor.r, WaterColor.g, WaterColor.b, NearAlpha));

        var far = GetOrCreateMat(Folder + "/SOF_Water_Far.mat", shader);
        // opaque colour roughly matching the near water seen over deep seabed
        SetupOpaque(far, FarColor);

        var nearMesh = SaveMesh(Folder + "/SOF_Water_NearMesh.asset", BuildSquare(NearSize));
        var farMesh  = SaveMesh(Folder + "/SOF_Water_FarMesh.asset", BuildRing(NearSize, FarSize));

        var old = GameObject.Find("Ocean");
        if (old != null) Undo.DestroyObjectImmediate(old);

        var root = new GameObject("Ocean");
        Undo.RegisterCreatedObjectUndo(root, "Build Ocean");
        root.transform.position = new Vector3(Center.x, SeaLevel, Center.z);

        MakePart(root.transform, "Water_Near", nearMesh, near);
        MakePart(root.transform, "Water_Far", farMesh, far);

        // Hide the old single-plane sea (keep its collider if it has one)
        var oldSea = GameObject.Find("Sea water");
        if (oldSea != null && oldSea.TryGetComponent(out MeshRenderer oldR))
        {
            Undo.RecordObject(oldR, "Hide old sea");
            oldR.enabled = false;
            Debug.Log("[Ocean] 'Sea water' renderer turned off (its collider is untouched).");
        }

        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root;
        Debug.Log("[Ocean] Built. Move the 'Ocean' object up/down to change the sea level.");
    }

    static void MakePart(Transform parent, string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    static Material GetOrCreateMat(string path, Shader shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        return m;
    }

    static void SetupTransparent(Material m, Color c)
    {
        m.SetColor("_Color", c);
        m.SetFloat("_Mode", 3);   // Transparent (keeps specular highlight)
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0);
        m.SetFloat("_Glossiness", 0.6f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_GlossyReflections", 0f);
        m.DisableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
    }

    static void SetupOpaque(Material m, Color c)
    {
        c.a = 1;
        m.SetColor("_Color", c);
        m.SetFloat("_Mode", 0);
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.Zero);
        m.SetFloat("_ZWrite", 1);
        m.SetFloat("_Glossiness", 0.6f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_GlossyReflections", 0f);
        m.DisableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
        m.SetOverrideTag("RenderType", "");
        m.renderQueue = -1;
        EditorUtility.SetDirty(m);
    }

    static Mesh SaveMesh(string path, Mesh mesh)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(mesh, existing); return existing; }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // Flat square centred at origin, facing up
    static Mesh BuildSquare(float size)
    {
        float h = size * 0.5f;
        var m = new Mesh { name = "SOF_Water_Near" };
        m.vertices = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) };
        m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    // Square ring: outer square with a square hole where the near water is
    static Mesh BuildRing(float inner, float outer)
    {
        float a = inner * 0.5f, b = outer * 0.5f;
        var v = new[] {
            new Vector3(-b,0,-b), new Vector3(-b,0,b), new Vector3(b,0,b), new Vector3(b,0,-b),   // 0-3 outer
            new Vector3(-a,0,-a), new Vector3(-a,0,a), new Vector3(a,0,a), new Vector3(a,0,-a)    // 4-7 inner
        };
        var m = new Mesh { name = "SOF_Water_Far" };
        m.vertices = v;
        var uv = new Vector2[v.Length];
        for (int i = 0; i < v.Length; i++) uv[i] = new Vector2(v[i].x / outer + 0.5f, v[i].z / outer + 0.5f);
        m.uv = uv;
        m.triangles = new[] {
            0,1,5, 0,5,4,   // left
            1,2,6, 1,6,5,   // top
            2,3,7, 2,7,6,   // right
            3,0,4, 3,4,7    // bottom
        };
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }
}
