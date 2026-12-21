using UnityEngine;

// Carries the colour script's arc through one continuous walk.
//
// The art bible gives the corridor "cold mist, distant, fragmentary; osmanthus is the only warm
// colour" (85% cool) and the lake "warm gold with cold city light" (55% warm). Scene 4 is a single
// space, so instead of cutting between them this blends one preset into the other by how far the
// viewer has walked along the route: entrance -> corridor end -> west along the terrace to the jetty.
//
// Everything it drives is global state that is already being paid for: fog colour and density,
// the trilight ambient, the sun, the sky material and one shader-global tint for the unlit ground
// shaders. No post-processing, no extra passes -- safe for standalone Quest.
[DisallowMultipleComponent]
public class AtmosphereDirector : MonoBehaviour
{
    [System.Serializable]
    public struct Preset
    {
        [Header("Sky")]
        public Color skyTop;
        public Color skyHorizon;      // also the fog colour, so geometry fades into the sky
        public Color skyBottom;
        public Color sunGlow;
        [Range(0f, 2f)] public float sunGlowStrength;

        [Header("Fog (exponential squared)")]
        public float fogDensity;

        [Header("Ambient (trilight)")]
        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;

        [Header("Sun")]
        public Color sunColor;
        public float sunIntensity;
        [Tooltip("Euler rotation of the directional light. The lake preset drops it low in the west, ahead of the jetty view.")]
        public Vector3 sunRotation;

        [Header("Unlit surfaces (ground, paving, treeline)")]
        public Color unlitTint;
    }

    [Header("Wiring")]
    public Light sun;
    [Tooltip("Template sky material. A runtime copy is driven so the asset on disk never changes.")]
    public Material skyMaterial;

    [Header("Presets")]
    public Preset corridor;
    public Preset lake;

    [Header("Route (XZ, metres)")]
    [Tooltip("The walked route in order. Progress is the distance along it to the viewer's nearest point.")]
    public Vector2[] route =
    {
        new Vector2(0f, -30f),   // entrance
        new Vector2(0f, 20f),    // corridor end, the turn west
        new Vector2(-22f, 20f),  // jetty tip
    };
    [Tooltip("Metres along the route where warming begins. Default: just past the second memory.")]
    public float warmStart = 30f;
    [Tooltip("Metres along the route where the lake preset is fully in. Default: onto the terrace.")]
    public float warmEnd = 62f;
    [Tooltip("Seconds to settle on a new blend, so turning or stepping back never snaps the light.")]
    public float smoothing = 1.5f;

    [Header("Debug")]
    [Range(0f, 1f)] public float previewBlend;
    public bool usePreviewBlend;

    private static readonly int TopId = Shader.PropertyToID("_TopColor");
    private static readonly int HorizonId = Shader.PropertyToID("_HorizonColor");
    private static readonly int BottomId = Shader.PropertyToID("_BottomColor");
    private static readonly int SunGlowId = Shader.PropertyToID("_SunColor");
    private static readonly int SunGlowStrengthId = Shader.PropertyToID("_SunStrength");
    private static readonly int SunDirId = Shader.PropertyToID("_SunDirection");
    private static readonly int UnlitTintId = Shader.PropertyToID("_OsmUnlitTint");
    private static readonly int UnlitTintWeightId = Shader.PropertyToID("_OsmUnlitTintWeight");

    private Material _sky;
    private float _blend;
    private float _velocity;

    public float Blend => _blend;

    private void Awake()
    {
        if (skyMaterial != null)
        {
            _sky = new Material(skyMaterial) { name = skyMaterial.name + " (Runtime)" };
            RenderSettings.skybox = _sky;
        }
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;

        _blend = TargetBlend();
        Apply(_blend);
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(UnlitTintWeightId, 0f);
    }

    private void OnDestroy()
    {
        if (_sky != null) Destroy(_sky);
    }

    private void Update()
    {
        _blend = Mathf.SmoothDamp(_blend, TargetBlend(), ref _velocity, Mathf.Max(0.01f, smoothing));
        Apply(_blend);
    }

    private float TargetBlend()
    {
        if (usePreviewBlend) return previewBlend;
        Camera cam = Camera.main;
        if (cam == null || route == null || route.Length < 2) return 0f;
        float along = DistanceAlongRoute(new Vector2(cam.transform.position.x, cam.transform.position.z));
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(warmStart, warmEnd, along));
    }

    // Distance along the route polyline to the point on it nearest the viewer.
    public float DistanceAlongRoute(Vector2 p)
    {
        float best = float.MaxValue, bestAlong = 0f, walked = 0f;
        for (int i = 0; i < route.Length - 1; i++)
        {
            Vector2 a = route[i], b = route[i + 1];
            Vector2 ab = b - a;
            float len = ab.magnitude;
            float t = len > 1e-4f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / (len * len)) : 0f;
            float d = (a + ab * t - p).sqrMagnitude;
            if (d < best) { best = d; bestAlong = walked + t * len; }
            walked += len;
        }
        return bestAlong;
    }

    private void Apply(float k)
    {
        Color horizon = Color.Lerp(corridor.skyHorizon, lake.skyHorizon, k);

        RenderSettings.fogColor = horizon;
        RenderSettings.fogDensity = Mathf.Lerp(corridor.fogDensity, lake.fogDensity, k);
        RenderSettings.ambientSkyColor = Color.Lerp(corridor.ambientSky, lake.ambientSky, k);
        RenderSettings.ambientEquatorColor = Color.Lerp(corridor.ambientEquator, lake.ambientEquator, k);
        RenderSettings.ambientGroundColor = Color.Lerp(corridor.ambientGround, lake.ambientGround, k);

        if (sun != null)
        {
            sun.color = Color.Lerp(corridor.sunColor, lake.sunColor, k);
            sun.intensity = Mathf.Lerp(corridor.sunIntensity, lake.sunIntensity, k);
            sun.transform.rotation = Quaternion.Slerp(Quaternion.Euler(corridor.sunRotation), Quaternion.Euler(lake.sunRotation), k);
        }

        if (_sky != null)
        {
            _sky.SetColor(TopId, Color.Lerp(corridor.skyTop, lake.skyTop, k));
            _sky.SetColor(HorizonId, horizon);
            _sky.SetColor(BottomId, Color.Lerp(corridor.skyBottom, lake.skyBottom, k));
            _sky.SetColor(SunGlowId, Color.Lerp(corridor.sunGlow, lake.sunGlow, k));
            _sky.SetFloat(SunGlowStrengthId, Mathf.Lerp(corridor.sunGlowStrength, lake.sunGlowStrength, k));
            if (sun != null) _sky.SetVector(SunDirId, -sun.transform.forward);
        }

        Shader.SetGlobalColor(UnlitTintId, Color.Lerp(corridor.unlitTint, lake.unlitTint, k));
        Shader.SetGlobalFloat(UnlitTintWeightId, 1f);
    }
}
