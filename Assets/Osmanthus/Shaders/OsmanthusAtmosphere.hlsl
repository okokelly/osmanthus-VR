#ifndef OSMANTHUS_ATMOSPHERE_INCLUDED
#define OSMANTHUS_ATMOSPHERE_INCLUDED

// Shared by the scene's hand-written unlit shaders (ground, paving, treeline, lake vista).
//
// Unlit surfaces ignore the sun and ambient, so on their own they cannot follow the walk from the
// cold corridor to the warm lake: the lawn stayed the same bright green whatever the light did.
// AtmosphereDirector sets this global tint as the player advances, and these shaders multiply it in.
//
// Globals that were never set read as zero, so a weight of 0 (edit mode before the director has
// run, or a scene without one) leaves the colour exactly as authored.
half4 _OsmUnlitTint;
half _OsmUnlitTintWeight;

half3 OsmApplyUnlitTint(half3 col)
{
    return col * lerp(half3(1.0h, 1.0h, 1.0h), _OsmUnlitTint.rgb, _OsmUnlitTintWeight);
}

#endif
