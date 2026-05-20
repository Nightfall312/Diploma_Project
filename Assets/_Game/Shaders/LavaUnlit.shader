Shader "Custom/LavaUnlit"
{
    Properties
    {
        _LavaTex       ("Lava Base Color",  2D)     = "white" {}
        _EmissiveTex   ("Lava Emissive",    2D)     = "black" {}
        _NormalTex     ("Lava Normal",      2D)     = "bump"  {}
        _ScrollSpeed   ("Scroll Speed",     Float)  = 0.05
        _Tiling        ("Tiling",           Float)  = 3.0
        _EmissiveBoost ("Emissive Boost",   Float)  = 4.0
        _GlowColor     ("Glow Color",       Color)  = (1, 0.35, 0, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  fogFactor   : TEXCOORD2;
            };

            TEXTURE2D(_LavaTex);     SAMPLER(sampler_LavaTex);
            TEXTURE2D(_EmissiveTex); SAMPLER(sampler_EmissiveTex);
            TEXTURE2D(_NormalTex);   SAMPLER(sampler_NormalTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _LavaTex_ST;
                float  _ScrollSpeed;
                float  _Tiling;
                float  _EmissiveBoost;
                float4 _GlowColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS    = TransformObjectToWorldNormal(IN.normalOS);

                // Two layers of UVs scrolling in opposite directions for a flowing lava effect
                OUT.uv       = IN.uv * _Tiling;
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;

                // Two panning layers for visual depth
                float2 uv1 = IN.uv + float2( _ScrollSpeed,  _ScrollSpeed * 0.5) * t;
                float2 uv2 = IN.uv + float2(-_ScrollSpeed * 0.7, _ScrollSpeed * 0.3) * t;

                half4 lava1 = SAMPLE_TEXTURE2D(_LavaTex,     sampler_LavaTex,     uv1);
                half4 lava2 = SAMPLE_TEXTURE2D(_LavaTex,     sampler_LavaTex,     uv2);
                half4 emit1 = SAMPLE_TEXTURE2D(_EmissiveTex, sampler_EmissiveTex, uv1);
                half4 emit2 = SAMPLE_TEXTURE2D(_EmissiveTex, sampler_EmissiveTex, uv2);

                // Blend the two layers
                half4 baseColor = (lava1 + lava2) * 0.5;
                half4 emissive  = (emit1 + emit2) * 0.5;

                // Simple diffuse lighting
                Light mainLight    = GetMainLight();
                half  NdotL        = saturate(dot(normalize(IN.normalWS), mainLight.direction));
                half3 lighting     = mainLight.color * (NdotL * 0.6 + 0.4); // 0.4 ambient floor

                half3 lit    = baseColor.rgb * lighting;
                half3 glow   = emissive.rgb * _GlowColor.rgb * _EmissiveBoost;
                half3 result = lit + glow;

                result = MixFog(result, IN.fogFactor);
                return half4(result, 1.0);
            }
            ENDHLSL
        }

        // Shadow caster pass so the cube still casts shadows
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex   vertShadow
            #pragma fragment fragShadow

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            struct AttrShadow { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct VaryShadow { float4 positionHCS : SV_POSITION; };

            CBUFFER_START(UnityPerMaterial)
                float4 _LavaTex_ST;
                float  _ScrollSpeed;
                float  _Tiling;
                float  _EmissiveBoost;
                float4 _GlowColor;
            CBUFFER_END

            VaryShadow vertShadow(AttrShadow IN)
            {
                VaryShadow OUT;
                float3 posWS    = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                float4 posHCS   = TransformWorldToHClip(ApplyShadowBias(posWS, normalWS, _MainLightPosition.xyz));
                OUT.positionHCS = posHCS;
                return OUT;
            }

            half4 fragShadow(VaryShadow IN) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
