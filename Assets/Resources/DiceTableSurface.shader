Shader "Game/Dice Table Surface"
{
    Properties
    {
        [MainTexture] _MainTex ("Surface", 2D) = "white" {}
        [MainColor] _Color ("Tint", Color) = (1, 1, 1, 1)
        _Shading ("Shading", Range(0, 1)) = 0
        _UseVertexColor ("Use Vertex Color", Float) = 0
        _ShadowA ("Contact Shadow A", Vector) = (0, 0, 1, 0)
        _ShadowB ("Contact Shadow B", Vector) = (0, 0, 1, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _ShadowA;
                float4 _ShadowB;
                float _Shading;
                float _UseVertexColor;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    output.color = input.color.rgb;
                #else
                    output.color = SRGBToLinear(input.color.rgb);
                #endif
                return output;
            }

            half Contact(float2 position, float4 shadow)
            {
                float2 offset = (position - shadow.xy) / shadow.z;
                return (1.0h - smoothstep(0.08h, 1.0h, dot(offset, offset))) * shadow.w;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 baseColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rgb * _Color.rgb;
                baseColor *= lerp(half3(1, 1, 1), input.color, _UseVertexColor);
                half3 normal = normalize(input.normalWS);
                half3 key = normalize(half3(-0.45h, 0.95h, -0.33h));
                half light = 0.63h + 0.37h * saturate(dot(normal, key));
                half3 view = normalize(GetCameraPositionWS() - input.positionWS);
                half gloss = pow(saturate(dot(normal, normalize(key + view))), 20.0h) * 0.075h;
                half shade = 1.0h - max(Contact(input.positionWS.xz, _ShadowA), Contact(input.positionWS.xz, _ShadowB));
                return half4((baseColor * lerp(1.0h, light, _Shading) + gloss * _Shading) * shade, 1.0h);
            }
            ENDHLSL
        }
    }
}
