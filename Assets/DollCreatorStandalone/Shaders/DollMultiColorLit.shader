Shader "Doll/MultiColor Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Color", 2D) = "white" {}
        [MainColor] _BaseColor("Base Tint", Color) = (1,1,1,1)
        _ColorMaskXYZ("Color Mask XYZ", 2D) = "black" {}
        [Enum(Grayscale Bands,0,RGB Channels,1)] _MaskMode("Mask Mode", Float) = 0
        _MaskTransition("Grayscale Transition", Range(0.001,0.25)) = 0.04
        _MaskBandWidth("Grayscale Band Width", Range(0,0.25)) = 0.05
        _UseColorMask("Use Color Mask", Float) = 0
        _ColorX("Color X (White)", Color) = (1,1,1,1)
        _ColorY("Color Y (Gray)", Color) = (1,1,1,1)
        _ColorZ("Color Z (Black)", Color) = (1,1,1,1)
        _EnableX("Enable X", Float) = 1
        _EnableY("Enable Y", Float) = 1
        _EnableZ("Enable Z", Float) = 1
        _KeepOriginalX("Keep Original X", Float) = 0
        _KeepOriginalY("Keep Original Y", Float) = 0
        _KeepOriginalZ("Keep Original Z", Float) = 0
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0,2)) = 1
        _RoughnessMap("Roughness Map", 2D) = "white" {}
        _Roughness("Roughness Multiplier", Range(0,1)) = 1
        _MetallicMap("Metallic Map", 2D) = "black" {}
        _Metallic("Metallic Multiplier", Range(0,1)) = 0
        _OcclusionMap("Ambient Occlusion", 2D) = "white" {}
        _OcclusionStrength("AO Strength", Range(0,1)) = 1
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        Cull [_Cull]

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_ColorMaskXYZ); SAMPLER(sampler_ColorMaskXYZ);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_RoughnessMap); SAMPLER(sampler_RoughnessMap);
            TEXTURE2D(_MetallicMap); SAMPLER(sampler_MetallicMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _ColorMaskXYZ_ST;
                float4 _BumpMap_ST;
                float4 _RoughnessMap_ST;
                float4 _MetallicMap_ST;
                float4 _OcclusionMap_ST;
                half4 _BaseColor;
                half4 _ColorX;
                half4 _ColorY;
                half4 _ColorZ;
                half _MaskMode;
                half _MaskTransition;
                half _MaskBandWidth;
                half _UseColorMask;
                half _EnableX;
                half _EnableY;
                half _EnableZ;
                half _KeepOriginalX;
                half _KeepOriginalY;
                half _KeepOriginalZ;
                half _BumpScale;
                half _Roughness;
                half _Metallic;
                half _OcclusionStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                half3 vertexSH : TEXCOORD5;
                half4 fogAndVertexLight : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.tangentWS = half4(normalInputs.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = input.uv;
                output.shadowCoord = GetShadowCoord(positionInputs);
                output.vertexSH = SampleSHVertex(normalInputs.normalWS);
                output.fogAndVertexLight = half4(ComputeFogFactor(positionInputs.positionCS.z), VertexLighting(positionInputs.positionWS, normalInputs.normalWS));
                return output;
            }

            half3 GetZoneWeights(half3 maskValue)
            {
                if (_MaskMode > 0.5h)
                {
                    half3 weights = saturate(maskValue);
                    half total = max(1.0h, weights.r + weights.g + weights.b);
                    return weights / total;
                }

                half value = saturate(maskValue.r);
                half band = max(_MaskBandWidth, 0.001h);
                half edge = max(_MaskTransition, 0.001h);
                half wZ = 1.0h - smoothstep(band, band + edge, value);
                half wX = smoothstep(1.0h - band - edge, 1.0h - band, value);
                half wY = saturate(1.0h - wZ - wX);
                return half3(wX, wY, wZ);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 baseUV = TRANSFORM_TEX(input.uv, _BaseMap);
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV) * _BaseColor;
                // No mask = single-colour asset using Color X. The manager routes the
                // currently selected wheel zone into X until a mask is assigned.
                half3 weights = half3(1.0h, 0.0h, 0.0h);
                if (_UseColorMask > 0.5h)
                {
                    half3 maskSample = SAMPLE_TEXTURE2D(_ColorMaskXYZ, sampler_ColorMaskXYZ, TRANSFORM_TEX(input.uv, _ColorMaskXYZ)).rgb;
                    weights = GetZoneWeights(maskSample);
                }

                half3 tintX = lerp(_ColorX.rgb, half3(1,1,1), saturate(_KeepOriginalX));
                half3 tintY = lerp(_ColorY.rgb, half3(1,1,1), saturate(_KeepOriginalY));
                half3 tintZ = lerp(_ColorZ.rgb, half3(1,1,1), saturate(_KeepOriginalZ));
                weights *= half3(_EnableX, _EnableY, _EnableZ);
                half unassignedWeight = saturate(1.0h - weights.r - weights.g - weights.b);
                half3 colorFactor = tintX * weights.r + tintY * weights.g + tintZ * weights.b + unassignedWeight;
                half3 albedo = baseSample.rgb * colorFactor;

                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, TRANSFORM_TEX(input.uv, _BumpMap)), _BumpScale);
                half3 normalWS = normalize(input.normalWS);
                half3 tangentWS = normalize(input.tangentWS.xyz);
                half3 bitangentWS = normalize(cross(normalWS, tangentWS) * input.tangentWS.w);
                normalWS = normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + normalWS * normalTS.z);

                half roughness = saturate(SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap, TRANSFORM_TEX(input.uv, _RoughnessMap)).r * _Roughness);
                half metallic = saturate(SAMPLE_TEXTURE2D(_MetallicMap, sampler_MetallicMap, TRANSFORM_TEX(input.uv, _MetallicMap)).r * _Metallic);
                half ao = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, TRANSFORM_TEX(input.uv, _OcclusionMap)).r;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = input.shadowCoord;
                inputData.fogCoord = input.fogAndVertexLight.x;
                inputData.vertexLighting = input.fogAndVertexLight.yzw;
                inputData.bakedGI = SampleSHPixel(input.vertexSH, normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1,1,1,1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.specular = half3(0.5h, 0.5h, 0.5h);
                surfaceData.smoothness = 1.0h - roughness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = lerp(1.0h, ao, _OcclusionStrength);
                surfaceData.emission = 0;
                surfaceData.alpha = baseSample.a;
                surfaceData.clearCoatMask = 0;
                surfaceData.clearCoatSmoothness = 0;
                half4 result = UniversalFragmentPBR(inputData, surfaceData);
                result.rgb = MixFog(result.rgb, inputData.fogCoord);
                return result;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/Meta"
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
