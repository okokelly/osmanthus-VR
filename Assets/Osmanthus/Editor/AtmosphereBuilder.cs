using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Sky, fog, ambient and sun for Scene 4, following the colour script.
//
// Before this the scene used Unity's default procedural skybox -- a clear blue noon -- with fog so
// thin it barely registered, so the corridor read as a sunny park rather than the art bible's cold,
// distant, fragmentary memory. This builds:
//
//   * M_AtmosphereSky: a three-stop gradient sky whose horizon equals the fog colour.
//   * "11 Atmosphere": an AtmosphereDirector holding a corridor preset (Act I, cold mist blue-grey)
//     and a lake preset (Act III, warm gold haze), blended by how far the viewer has walked.
//   * Static RenderSettings set to the corridor preset, so the editor shows the opening look.
//
// Palette anchors from the art bible: cold mist blue-grey #6F8B9A, dusk ivory #E0D3B6,
// osmanthus gold #E0A943, city cold white #BFCED3, charcoal wood shadow #1D252A.
//
// Idempotent: rebuilds the "11 Atmosphere" root and overwrites the sky material every run.
public static class AtmosphereBuilder
{
    private const string ScenePath = "Assets/Osmanthus/Scenes/04_CompleteCorridorLake.unity";
    private const string SkyShaderName = "Osmanthus/AtmosphereSky";
    private const string SkyMaterialPath = "Assets/Osmanthus/Materials/M_AtmosphereSky.mat";
    private const string RootName = "11 Atmosphere";

    // Act I. Overcast, so the sun is weak and high and the ambient does most of the work: the
    // corridor should read by soft value differences, not by a hard key light. Fog is dense enough
    // that the far end of the 50 m corridor dissolves, leaving the guide flower's halo to lead.
    private static AtmosphereDirector.Preset Corridor()
    {
        return new AtmosphereDirector.Preset
        {
            skyTop = Hex("#4F6470"),
            skyHorizon = Hex("#8C9DA6"),
            skyBottom = Hex("#66767E"),
            sunGlow = Hex("#C9D3D8"),
            sunGlowStrength = 0.12f,
            fogDensity = 0.032f,
            ambientSky = Hex("#7C929E"),
            ambientEquator = Hex("#56656C"),
            ambientGround = Hex("#2B302F"),
            sunColor = Hex("#AFC0CA"),
            sunIntensity = 0.55f,
            sunRotation = new Vector3(50f, 328f, 0f),
            unlitTint = Hex("#A9B7BD"),
        };
    }

    // Act III. Dusk, not noon: the colour script's lake panel is dark with gold in it, not a bright
    // beige wash. Low sun in the west, straight ahead of the jetty view; the zenith stays a cool
    // blue-grey so the city film keeps its cold white against the gold. Fog thins right out so the
    // far shore (lake vista ~20 m off the terrace) stays legible. A brighter first pass here, with
    // the sun at full strength facing the viewer, blew the rockery and terrace out to white.
    private static AtmosphereDirector.Preset Lake()
    {
        return new AtmosphereDirector.Preset
        {
            skyTop = Hex("#3E4B5E"),
            skyHorizon = Hex("#A48C6C"),
            skyBottom = Hex("#5A4F45"),
            sunGlow = Hex("#FFC98A"),
            sunGlowStrength = 0.45f,
            fogDensity = 0.007f,
            ambientSky = Hex("#6C7884"),
            ambientEquator = Hex("#7E6A55"),
            ambientGround = Hex("#352D27"),
            sunColor = Hex("#E9A866"),
            sunIntensity = 0.75f,
            sunRotation = new Vector3(14f, 75f, 0f),
            unlitTint = Hex("#A08D72"),
        };
    }

    [MenuItem("Osmanthus/Scene 4/Build Atmosphere")]
    public static void Build()
    {
        Scene scene = OpenScene();

        Light sun = FindSun();
        if (sun == null)
            throw new System.InvalidOperationException("No directional light in the scene to drive as the sun.");

        AtmosphereDirector.Preset corridor = Corridor();
        Material sky = BuildSkyMaterial(corridor, sun);

        RemovePrevious();
        GameObject root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, scene);
        AtmosphereDirector director = root.AddComponent<AtmosphereDirector>();
        director.sun = sun;
        director.skyMaterial = sky;
        director.corridor = corridor;
        director.lake = Lake();

        ApplyStatic(corridor, sky, sun);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[Osmanthus] Atmosphere built: gradient sky, corridor -> lake presets on '" + RootName + "'.");
    }

    // The opening look, baked into the scene so the editor and the first frame match Act I.
    private static void ApplyStatic(AtmosphereDirector.Preset p, Material sky, Light sun)
    {
        RenderSettings.skybox = sky;
        RenderSettings.sun = sun;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = p.skyHorizon;
        RenderSettings.fogDensity = p.fogDensity;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = p.ambientSky;
        RenderSettings.ambientEquatorColor = p.ambientEquator;
        RenderSettings.ambientGroundColor = p.ambientGround;

        Undo.RecordObject(sun, "Atmosphere sun");
        Undo.RecordObject(sun.transform, "Atmosphere sun");
        sun.color = p.sunColor;
        sun.intensity = p.sunIntensity;
        sun.transform.rotation = Quaternion.Euler(p.sunRotation);

        // Refresh the ambient probe and default reflection from the new sky.
        DynamicGI.UpdateEnvironment();
    }

    private static Material BuildSkyMaterial(AtmosphereDirector.Preset p, Light sun)
    {
        Shader shader = Shader.Find(SkyShaderName);
        if (shader == null)
            throw new System.InvalidOperationException("Shader '" + SkyShaderName + "' not found; has it compiled?");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, SkyMaterialPath);
        }
        mat.shader = shader;
        mat.SetColor("_TopColor", p.skyTop);
        mat.SetColor("_HorizonColor", p.skyHorizon);
        mat.SetColor("_BottomColor", p.skyBottom);
        mat.SetColor("_SunColor", p.sunGlow);
        mat.SetFloat("_SunStrength", p.sunGlowStrength);
        mat.SetVector("_SunDirection", Quaternion.Euler(p.sunRotation) * Vector3.back);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Light FindSun()
    {
        if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional) return RenderSettings.sun;
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            if (l.type == LightType.Directional) return l;
        return null;
    }

    private static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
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
