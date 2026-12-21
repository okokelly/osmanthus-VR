using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Swaps the blockout corridor's flat beams, slab ceilings and rod lattices for the painted detail
// kit (ArtSource/LongCorridor/build_corridor_detail_kit.py -> LongCorridor_DetailKit.fbx).
//
// The blockout reads at a distance but every surface a walking player actually looks at -- the
// beams at eye level, the ceiling overhead, the lattice framing each bay -- was a single flat
// colour. The kit pieces are authored at the blockout's exact dimensions, so each one is dropped
// onto the bounds of the piece it replaces and rotated to match its long axis. The originals only
// have their renderers switched off: colliders, names and anything else that looks them up stay.
//
// One atlas, one material for the whole kit, all marked static: it batches.
//
// Idempotent: rebuilds the "12 Corridor Detail" root every run. "Remove" restores the blockout.
public static class CorridorDetailBuilder
{
    private const string ScenePath = "Assets/Osmanthus/Scenes/04_CompleteCorridorLake.unity";
    private const string KitPath = "Assets/Art/Models/LongCorridor/LongCorridor_DetailKit.fbx";
    private const string AtlasPath = "Assets/Art/Models/LongCorridor/Textures/T_CorridorKit_Atlas.png";
    private const string MaterialPath = "Assets/Osmanthus/Materials/M_CorridorKit.mat";
    private const string ArchitectureName = "01 Architecture - Two Straight Sets and Pavilion Turn";
    private const string RootName = "12 Corridor Detail";
    private const string RetiredPillarMaterial = "M_Pillar_InteractiveMask";

    // Leftovers of the first design's three memory pillars. Nothing interacts with them any more,
    // but they still wore the pale mask material, so every few bays one column read ivory among
    // the green ones.
    private static readonly Regex RetiredPillar = new Regex(@"^Pillar_Interactive_\d+$");
    private static readonly Regex OrdinaryPillar = new Regex(@"_Pillar_\d+(_\d+)?$");

    // Blockout piece (by name) -> kit mesh. A null kit means "hide only": the piece it pairs with
    // already covers that space (the medallion sits on the ceiling panel, the lattice rods inside
    // the lattice top's span).
    private static readonly (Regex pattern, string kit)[] Swaps =
    {
        (new Regex(@"_LongBeam_(\d+)_"), "Kit_Beam_"),     // suffix A/B chosen per bay
        (new Regex(@"_PaintBand_"), "Kit_Band"),
        (new Regex(@"_CrossBeam_"), "Kit_CrossBeam"),
        (new Regex(@"_PaintedTie_"), "Kit_Tie"),
        (new Regex(@"_CeilingPanel_"), "Kit_Ceiling"),
        (new Regex(@"_CeilingMedallion_"), null),
        (new Regex(@"_LatticeTop_"), "Kit_Lattice"),
        (new Regex(@"_Lattice[AB]_"), null),
    };

    [MenuItem("Osmanthus/Scene 4/Build Corridor Detail")]
    public static void Build()
    {
        Scene scene = OpenScene();
        ConfigureImport();

        Dictionary<string, Mesh> kit = LoadKit();
        Material material = BuildMaterial();

        Transform architecture = FindArchitecture();
        RestoreBlockout(architecture);
        RemovePrevious();

        GameObject root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, scene);

        int placed = 0, hidden = 0;
        foreach (MeshRenderer source in architecture.GetComponentsInChildren<MeshRenderer>(true))
        {
            foreach ((Regex pattern, string kitName) in Swaps)
            {
                Match m = pattern.Match(source.name);
                if (!m.Success) continue;

                if (kitName != null)
                {
                    string meshName = kitName;
                    if (kitName == "Kit_Beam_")
                    {
                        // Alternate the blue-led and green-led paintings bay by bay, offset per side,
                        // the way Su painting alternates across a run of beams.
                        int bay = int.Parse(m.Groups[1].Value);
                        bool north = source.name.EndsWith("_N");
                        meshName += ((bay + (north ? 1 : 0)) % 2 == 0) ? "A" : "B";
                    }
                    Place(kit[meshName], material, source, root.transform);
                    placed++;
                }
                source.enabled = false;
                hidden++;
                break;
            }
        }

        int pillars = SetRetiredPillars(architecture, restore: false);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Osmanthus] Corridor detail built: {placed} kit pieces placed, {hidden} blockout renderers hidden, {pillars} retired pillars repainted.");
    }

    [MenuItem("Osmanthus/Scene 4/Remove Corridor Detail")]
    public static void Remove()
    {
        Scene scene = OpenScene();
        Transform architecture = FindArchitecture();
        RestoreBlockout(architecture);
        SetRetiredPillars(architecture, restore: true);
        RemovePrevious();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("[Osmanthus] Corridor detail removed; blockout restored.");
    }

    // Each kit mesh's origin is authored at the centre of the blockout piece it replaces (for the
    // ceiling, the panel centre the arch rises from; for the lattice, its top rail), and every piece
    // is symmetric along its length and across it. So placement is: origin on the original's bounds
    // centre, yaw 90 when the two run along different axes.
    private static void Place(Mesh mesh, Material material, Renderer source, Transform parent)
    {
        Bounds b = source.bounds;
        bool alongZ = b.size.z > b.size.x;
        bool kitAlongZ = mesh.bounds.size.z > mesh.bounds.size.x;

        GameObject go = new GameObject(source.name + "_Detail");
        go.transform.SetParent(parent, false);
        go.transform.position = b.center;
        go.transform.rotation = alongZ != kitAlongZ ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;  // no realtime shadows in scene
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
    }

    private static Dictionary<string, Mesh> LoadKit()
    {
        var kit = new Dictionary<string, Mesh>();
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(KitPath))
            if (o is Mesh m) kit[m.name] = m;
        foreach (string required in new[] { "Kit_Beam_A", "Kit_Beam_B", "Kit_Band", "Kit_CrossBeam", "Kit_Tie", "Kit_Ceiling", "Kit_Lattice" })
            if (!kit.ContainsKey(required))
                throw new System.IO.FileNotFoundException("Detail kit mesh missing: " + required, KitPath);
        return kit;
    }

    private static Material BuildMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        mat.shader = Shader.Find("Universal Render Pipeline/Lit");
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.12f);
        mat.SetFloat("_Metallic", 0f);
        // Painted timber: no specular glints, and it saves the specular term on Quest.
        mat.SetFloat("_SpecularHighlights", 0f);
        mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        mat.SetFloat("_EnvironmentReflections", 0f);
        mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureImport()
    {
        if (AssetImporter.GetAtPath(KitPath) is ModelImporter model)
        {
            bool dirty = model.materialImportMode != ModelImporterMaterialImportMode.None
                      || model.importCameras || model.importLights || model.importAnimation
                      || model.meshCompression != ModelImporterMeshCompression.Medium;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importCameras = false;
            model.importLights = false;
            model.importAnimation = false;
            model.meshCompression = ModelImporterMeshCompression.Medium;
            model.isReadable = false;
            if (dirty) model.SaveAndReimport();
        }

        if (AssetImporter.GetAtPath(AtlasPath) is TextureImporter tex)
        {
            // 1K atlas per the art bible's Quest guardrail; mips + mild aniso so the painted beams
            // hold up at the grazing angles a walking player sees them from.
            bool dirty = tex.maxTextureSize != 1024 || !tex.mipmapEnabled || tex.anisoLevel != 4 || !tex.sRGBTexture;
            tex.textureType = TextureImporterType.Default;
            tex.sRGBTexture = true;
            tex.mipmapEnabled = true;
            tex.anisoLevel = 4;
            tex.filterMode = FilterMode.Trilinear;
            tex.maxTextureSize = 1024;
            tex.wrapMode = TextureWrapMode.Clamp;
            if (dirty) tex.SaveAndReimport();
        }
    }

    private static int SetRetiredPillars(Transform architecture, bool restore)
    {
        Material target = null;
        if (restore)
        {
            string[] guids = AssetDatabase.FindAssets(RetiredPillarMaterial + " t:Material");
            foreach (string guid in guids)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && m.name == RetiredPillarMaterial) { target = m; break; }
            }
        }
        else
        {
            foreach (MeshRenderer r in architecture.GetComponentsInChildren<MeshRenderer>(true))
                if (OrdinaryPillar.IsMatch(r.name) && !r.name.StartsWith("Pavilion")) { target = r.sharedMaterial; break; }
        }
        if (target == null) return 0;

        int count = 0;
        foreach (MeshRenderer r in architecture.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!RetiredPillar.IsMatch(r.name)) continue;
            r.sharedMaterial = target;
            count++;
        }
        return count;
    }

    private static void RestoreBlockout(Transform architecture)
    {
        foreach (MeshRenderer r in architecture.GetComponentsInChildren<MeshRenderer>(true))
            foreach ((Regex pattern, string _) in Swaps)
                if (pattern.IsMatch(r.name)) { r.enabled = true; break; }
    }

    private static Transform FindArchitecture()
    {
        GameObject go = GameObject.Find(ArchitectureName);
        if (go == null) throw new System.InvalidOperationException("'" + ArchitectureName + "' not found in scene.");
        return go.transform;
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
