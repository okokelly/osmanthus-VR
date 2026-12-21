Shader "Osmanthus/AtmosphereSky"
{
    // Skybox for the corridor-to-lake walk. Three-stop vertical gradient plus a soft glow around
    // the sun, nothing else: no clouds, no textures, one pass, a handful of ALU per pixel.
    //
    // The horizon colour is meant to match the scene fog colour (AtmosphereDirector drives both
    // from one value), so distant geometry dissolves into the sky instead of ending at a seam.
    // The built-in procedural sky always read as a clear blue noon, which fought the cold mist of
    // the first act and the gold of the last.
    Properties
    {
        _TopColor ("Zenith", Color) = (0.30,0.40,0.46,1)
        _HorizonColor ("Horizon (match fog)", Color) = (0.54,0.61,0.65,1)
        _BottomColor ("Below Horizon", Color) = (0.36,0.43,0.46,1)
        _TopExponent ("Zenith Falloff", Range(0.1,4)) = 0.55
        _BottomExponent ("Below Falloff", Range(0.1,4)) = 0.6
        _HorizonLift ("Horizon Band Height", Range(-0.3,0.3)) = 0.02
        _SunColor ("Sun Glow", Color) = (0.80,0.82,0.82,1)
        _SunDirection ("Sun Direction (towards sun)", Vector) = (0.3,0.4,-0.8,0)
        _SunSize ("Sun Glow Tightness", Range(1,256)) = 6
        _SunStrength ("Sun Glow Strength", Range(0,2)) = 0.15
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _BottomColor;
                half _TopExponent;
                half _BottomExponent;
                half _HorizonLift;
                half4 _SunColor;
                float4 _SunDirection;
                half _SunSize;
                half _SunStrength;
            CBUFFER_END

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.direction = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.direction);
                float y = dir.y - _HorizonLift;

                half up = pow(saturate(y), _TopExponent);
                half down = pow(saturate(-y), _BottomExponent);
                half3 col = lerp(_HorizonColor.rgb, _TopColor.rgb, up);
                col = lerp(col, _BottomColor.rgb, down);

                float3 sunDir = normalize(_SunDirection.xyz + float3(0.0, 1e-4, 0.0));
                half sun = pow(saturate(dot(dir, sunDir)), _SunSize) * _SunStrength;
                col += _SunColor.rgb * sun;

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
