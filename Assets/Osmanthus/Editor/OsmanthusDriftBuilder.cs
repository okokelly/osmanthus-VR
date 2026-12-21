using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Fine osmanthus florets drifting through the whole walk, and a clear line between scenery and the
// one flower the player can touch.
//
// Three tiers, kept apart on purpose:
//   * Guide flower (touchable): its own emissive gold material -- the only self-lit object in the
//     scene, so it holds in the fog -- plus the existing breathing halo and ground ring while armed.
//   * Decorative floating flowers: never the guide's material, and never larger than 75% of it.
//     Before this five of them wore the guide's exact bright material and some were bigger than it,
//     so the moment the halo switched off there was nothing to tell them apart.
//   * Drifting florets: 1-3.5 cm, hundreds, unlit and fogged, tumbling on the breeze toward the lake.
//     Different in scale, motion and finish from anything touchable; atmosphere, not a target.
//
// Quest: one particle system around the viewer (world-space sim, so only births follow the player),
// ~600 small billboards, no sorting, no lights, low-quality noise. Unlit particle shader, alpha blended.
//
// Idempotent: rebuilds "13 Osmanthus Drift" and reapplies the flower tiers every run.
public static class OsmanthusDriftBuilder
{
    private const string ScenePath = "Assets/Osmanthus/Scenes/04_CompleteCorridorLake.unity";
    private const string RootName = "13 Osmanthus Drift";
    private const string TexturePath = "Assets/Osmanthus/Art/Osmanthus/T_OsmanthusFloret.png";
    private const string DriftMaterialPath = "Assets/Osmanthus/Materials/M_OsmanthusDrift.mat";
    private const string GuideMaterialPath = "Assets/Osmanthus/Materials/M_Osmanthus_Guide.mat";
    private const string BrightName = "M_Osmanthus_Golden_Bright";
    private const string MidName = "M_Osmanthus_Golden_Mid";
    private const float DecorMaxFraction = 0.75f;

    [MenuItem("Osmanthus/Scene 4/Build Osmanthus Drift")]
    public static void Build()
    {
        Scene scene = OpenScene();

        Texture2D floret = BuildFloretTexture();
        Material drift = BuildDriftMaterial(floret);

        RemovePrevious();
        GameObject root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, scene);
        ConfigureParticles(root.AddComponent<ParticleSystem>(), drift);
        root.AddComponent<OsmanthusDrift>();

        string tiers = SeparateTiers();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[Osmanthus] Osmanthus drift built. " + tiers);
    }

    // ------------------------------------------------------------------------------------------
    private static void ConfigureParticles(ParticleSystem ps, Material material)
    {
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 10f;
        main.loop = true;
        main.prewarm = false;                      // OsmanthusDrift prewarms at the viewer instead
        main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 14f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
        // Real florets are under a centimetre; 2-5 cm keeps them legible in a headset (a first pass
        // at 1.4-3.4 cm all but vanished past a few metres) while staying an order of magnitude
        // smaller than the ~0.37 m guide flower.
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(Hex("#E3AE4A", 0.95f), Hex("#F0D79A", 0.8f));
        main.gravityModifier = 0.0035f;            // a slow settle, not a fall
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 620;
        main.playOnAwake = true;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 54f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        // Dense close in, where a headset can resolve them, rather than thin across a wide field:
        // 10 x 3.6 x 10 m around the viewer, floor to just above the roof line.
        shape.scale = new Vector3(10f, 3.6f, 10f);
        shape.position = new Vector3(0f, 1.8f, 0f);
        shape.randomDirectionAmount = 1f;

        // Prevailing breeze: along the corridor and out toward the lake (north, then west).
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.10f, 0.03f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.05f, 0.03f);
        vel.z = new ParticleSystem.MinMaxCurve(0.00f, 0.12f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.quality = ParticleSystemNoiseQuality.Low;
        noise.octaveCount = 1;
        noise.strength = 0.16f;
        noise.frequency = 0.35f;
        noise.scrollSpeed = 0.15f;
        noise.rotationAmount = 0.35f;              // flutter

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);   // rad/s, tumbling

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(fade);

        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = material;
        r.sortMode = ParticleSystemSortMode.None;
        r.minParticleSize = 0f;
        r.maxParticleSize = 0.2f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        // Above the lake's haze and vista cards (sorting orders 1-6), so florets in front of the far
        // shore are not drawn underneath it; below the memory takeover (1000+), so the blackout hides them.
        r.sortingOrder = 7;
    }

    // ------------------------------------------------------------------------------------------
    // Separate the touchable guide from scenery.
    private static string SeparateTiers()
    {
        OsmanthusVideoSequence seq = Object.FindFirstObjectByType<OsmanthusVideoSequence>(FindObjectsInactive.Include);
        if (seq == null || seq.trigger == null) return "No guide flower found; tiers untouched.";
        Transform guide = seq.trigger.transform;

        Material bright = FindMaterial(BrightName);
        Material mid = FindMaterial(MidName);
        Material guideMat = BuildGuideMaterial(bright);

        float guideSize = 0f;
        foreach (Renderer r in guide.GetComponentsInChildren<Renderer>(true))
        {
            if (!IsFlower(r)) continue;
            r.sharedMaterial = guideMat;
            guideSize = Mathf.Max(guideSize, r.bounds.size.magnitude);
        }

        int recoloured = 0, shrunk = 0;
        float cap = guideSize * DecorMaxFraction;
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r.transform.IsChildOf(guide) || !IsFlower(r)) continue;
            if (r.sharedMaterial == bright && mid != null) { r.sharedMaterial = mid; recoloured++; }
            float size = r.bounds.size.magnitude;
            if (guideSize > 0f && size > cap)
            {
                r.transform.localScale *= cap / size;
                shrunk++;
            }
        }
        return $"Guide on its own emissive material; {recoloured} decorative flowers moved off the guide's material, {shrunk} scaled under {DecorMaxFraction:P0} of the guide.";
    }

    private static bool IsFlower(Renderer r)
    {
        Material m = r.sharedMaterial;
        return m != null && (m.name.StartsWith("M_Osmanthus_Golden") || m.name == "M_Osmanthus_Guide");
    }

    private static Material BuildGuideMaterial(Material template)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(GuideMaterialPath);
        if (mat == null)
        {
            mat = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, GuideMaterialPath);
        }
        if (template != null) mat.CopyPropertiesFromMaterial(template);
        // Self-lit gold: it holds its colour in the corridor fog where every other flower is muted.
        // Kept below 1 so it never depends on bloom (art bible: no bloom on Quest).
        mat.EnableKeyword("_EMISSION");
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        mat.SetColor("_EmissionColor", Hex("#E0A943", 1f) * 0.85f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ------------------------------------------------------------------------------------------
    // A four-petal floret, white with alpha so the particle colour tints it; the centre is a
    // touch darker so it reads as a flower rather than a dot even at 2 cm.
    private static Texture2D BuildFloretTexture()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float petalR = 0.24f, petalOffset = 0.21f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2((x + 0.5f) / size - 0.5f, (y + 0.5f) / size - 0.5f);
            float d = float.MaxValue;
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Vector2 c = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * petalOffset;
                d = Mathf.Min(d, (p - c).magnitude - petalR);
            }
            float alpha = Mathf.Clamp01(0.5f - d * size * 0.9f);
            float centre = Mathf.Clamp01(1f - p.magnitude / 0.12f);
            float v = Mathf.Lerp(1f, 0.72f, centre);
            tex.SetPixel(x, y, new Color(v, v * 0.97f, v * 0.9f, alpha));
        }
        tex.Apply();
        Directory.CreateDirectory(Path.GetDirectoryName(TexturePath));
        File.WriteAllBytes(TexturePath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);

        if (AssetImporter.GetAtPath(TexturePath) is TextureImporter imp)
        {
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.maxTextureSize = 64;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
    }

    private static Material BuildDriftMaterial(Texture2D floret)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(DriftMaterialPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, DriftMaterialPath);
        }
        mat.shader = shader;
        mat.SetTexture("_BaseMap", floret);
        mat.SetColor("_BaseColor", Color.white);
        // Transparent, alpha blended, no depth write, fogged; no soft particles (needs a depth texture).
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_SoftParticlesEnabled", 0f);
        mat.DisableKeyword("_SOFTPARTICLES_ON");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material FindMaterial(string name)
    {
        foreach (string guid in AssetDatabase.FindAssets(name + " t:Material"))
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m != null && m.name == name) return m;
        }
        return null;
    }

    private static Color Hex(string hex, float alpha)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
        c.a = alpha;
        return c;
    }

    private static Scene OpenScene()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        return scene;
    }

    private static void RemovePrevious()
    {
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include))
            if (go != null && go.name == RootName) Object.DestroyImmediate(go);
    }
}
