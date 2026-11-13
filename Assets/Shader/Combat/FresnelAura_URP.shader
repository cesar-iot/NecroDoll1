Shader "Custom/Combat/Fresnel Aura (URP)"
{
    Properties
    {
        [HDR] _AuraColor ("Aura Color", Color) = (1, 0.12, 0.04, 1)
        _Intensity ("Intensity", Float) = 2
        _AuraAlpha ("Alpha", Range(0, 1)) = 0.75
        _ShellWidth ("Shell Width (Object Units)", Float) = 0.025
        _FresnelPower ("Fresnel Power", Range(0.1, 8)) = 3
        _PulseSpeed ("Pulse Speed", Float) = 12
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
        }

        Pass
        {
            Name "FresnelAura"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _AuraColor;
                float _Intensity;
                float _AuraAlpha;
                float _ShellWidth;
                float _FresnelPower;
                float _PulseSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 normalOS = normalize(input.normalOS);
                float3 expandedPositionOS = input.positionOS.xyz + normalOS * max(0.0, _ShellWidth);
                output.positionWS = TransformObjectToWorld(expandedPositionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                // The shell displays backfaces; flip the normal for a conventional Fresnel rim.
                float3 normalWS = normalize(-input.normalWS);
                float ndv = saturate(dot(normalWS, viewDirWS));
                float fresnel = pow(saturate(1.0 - ndv), max(0.1, _FresnelPower));
                float pulse = 1.0 + 0.08 * sin(_Time.y * max(0.0, _PulseSpeed));
                float alpha = saturate(fresnel * _AuraAlpha * _AuraColor.a);
                half3 emission = _AuraColor.rgb * max(0.0, _Intensity) * pulse;
                return half4(emission, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
