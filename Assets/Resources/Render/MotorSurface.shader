Shader "WegMotor/MotorSurface"
{
    Properties
    {
        _BaseColor ("Cor", Color) = (1,1,1,1)
        _Roughness ("Rugosidade", Range(0,1)) = 0.55
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 0
        [Toggle] _ZWrite ("Z Write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Roughness;
            CBUFFER_END
            float4x4 _MotorWorldToLocal;
            float _MotorCut;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }
            half4 Frag(Varyings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 local = mul(_MotorWorldToLocal, float4(input.positionWS, 1)).xyz;
                if (_MotorCut > 1.5) clip(local.z + 0.06);
                else if (_MotorCut > 0.5 && local.x > -0.08 && local.y > -0.06) discard;
                half3 normal = normalize(input.normalWS) * IS_FRONT_VFACE(facing, 1.0, -1.0);
                Light key = GetMainLight();
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half diffuse = max(0, dot(normal, key.direction));
                half specular = pow(max(0, dot(normal, normalize(key.direction + view))), lerp(48, 8, _Roughness));
                half rim = pow(1 - saturate(dot(normal, view)), 3);
                half3 color = _BaseColor.rgb * (0.34 + 0.66 * diffuse * key.color) +
                    specular * (0.25 - _Roughness * 0.13) + rim * half3(0.065, 0.095, 0.13);
                return half4(color, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
