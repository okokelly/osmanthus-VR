using UnityEngine;

// Keeps the drifting-osmanthus emitter centred on the viewer.
//
// The particles simulate in world space, so moving the emitter only decides where new florets are
// born: there is always a volume of them around the player, wherever they walk, without paying for
// a field of particles across the whole 70 m route.
[RequireComponent(typeof(ParticleSystem))]
public class OsmanthusDrift : MonoBehaviour
{
    [Tooltip("World height the emitter box sits on (the corridor floor).")]
    public float floorY = 0.2f;
    [Tooltip("Seconds of drift simulated at start, so the air is already full where the player stands.")]
    public float prewarmSeconds = 12f;

    private void Start()
    {
        // The system's own prewarm runs wherever the emitter was saved (the scene origin, mid-corridor),
        // which left the entrance empty for the first ten seconds. Move first, then fill.
        Follow();
        ParticleSystem ps = GetComponent<ParticleSystem>();
        ps.Clear(true);
        ps.Simulate(prewarmSeconds, true, true, false);
        ps.Play(true);
    }

    private void LateUpdate()
    {
        Follow();
    }

    private void Follow()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 p = cam.transform.position;
        transform.position = new Vector3(p.x, floorY, p.z);
    }
}
