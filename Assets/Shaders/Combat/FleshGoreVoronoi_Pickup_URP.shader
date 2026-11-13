Shader "Custom/Combat/Flesh Gore Pickup Voronoi (URP)"
{
    Properties
    {
        [Header(Flesh Base)]
        _BaseFleshColor ("Base Flesh", Color) = (0.19, 0.025, 0.045, 1)
        _CellFleshColor ("Raised Tissue", Color) = (0.48, 0.075, 0.11, 1)
        _CreviceColor ("Deep Crevices", Color) = (0.035, 0.003, 0.009, 1)
        _PocketColor ("Blood Pockets", Color) = (0.28, 0.012, 0.035, 1)
        _CellVariation ("Cell Color Variation", Range(0, 1)) = 0.62
        _SurfaceMottle ("Surface Mottling", Range(0, 1)) = 0.32

        [Header(Voronoi Gore Pattern)]
        _VoronoiScale ("Voronoi Scale", Range(0.5, 20)) = 5.5
        _CreviceWidth ("Crevice Width", Range(0.002, 0.2)) = 0.035
        _CreviceSoftness ("Crevice Softness", Range(0.001, 0.2)) = 0.035
        _BloodPocketSize ("Blood Pocket Size", Range(0.02, 0.5)) = 0.13
        _BloodPocketStrength ("Blood Pocket Strength", Range(0, 1)) = 0.48

        [Header(Wet Flesh)]
        _Wetness ("Wet Specular Strength", Range(0, 1)) = 0.48
        _WetGloss ("Wet Glossiness", Range(0, 1)) = 0.78
        _GoreEmissionColor ("Gore Emission Color", Color) = (0.18, 0.008, 0.025, 1)
        _GoreEmission ("Gore Emission Strength", Range(0, 2)) = 0.16

        [Header(Pickup Indicator)]
        _PickupRimColor ("Pickup Rim Color", Color) = (1, 0.08, 0.19, 1)
        _PickupHighlight ("Pickup Highlight Enabled", Range(0, 1)) = 1
        _PickupGlow ("Pickup Glow Strength", Range(0, 3)) = 0.75
        _PickupRimPower ("Pickup Rim Sharpness", Range(0.5, 8)) = 3.2
        _PickupPulseSpeed ("Pickup Pulse Speed", Range(0, 5)) = 1.35
        _PickupPulseAmount ("Pickup Pulse Amount", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }
        LOD 250
        Cull Back
        ZWrite On

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseFleshColor;
                half4 _CellFleshColor;
                half4 _CreviceColor;
                half4 _PocketColor;
                half _CellVariation;
                half _SurfaceMottle;
                float _VoronoiScale;
                float _CreviceWidth;
                float _CreviceSoftness;
                float _BloodPocketSize;
                half _BloodPocketStrength;
                half _Wetness;
                half _WetGloss;
                half4 _GoreEmissionColor;
                half _GoreEmission;
                half4 _PickupRimColor;
                half _PickupHighlight;
                half _PickupGlow;
                half _PickupRimPower;
                half _PickupPulseSpeed;
                half _PickupPulseAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float3 Hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            // 3D Voronoi: edge is small near cell boundaries; nearestDistance is
            // useful for small darker blood pockets inside the cells.
            void Voronoi3D(float3 p, out float edge, out float cellRandom, out float nearestDistance)
            {
                float3 cell = floor(p);
                float3 f = frac(p);
                float nearest = 1e6;
                float secondNearest = 1e6;
                float randomValue = 0.5;

                [unroll]
                for (int z = -1; z <= 1; z++)
                {
                    [unroll]
                    for (int y = -1; y <= 1; y++)
                    {
                        [unroll]
                        for (int x = -1; x <= 1; x++)
                        {
                            float3 offset = float3((float)x, (float)y, (float)z);
                            float3 randomPoint = Hash33(cell + offset);
                            float3 delta = offset + (0.18 + 0.64 * randomPoint) - f;
                            float distanceSquared = dot(delta, delta);
                            if (distanceSquared < nearest)
                            {
                                secondNearest = nearest;
                                nearest = distanceSquared;
                                randomValue = randomPoint.x;
                            }
                            else if (distanceSquared < secondNearest)
                            {
                                secondNearest = distanceSquared;
                            }
                        }
                    }
                }

                float nearestRoot = sqrt(max(nearest, 0.0));
                float secondRoot = sqrt(max(secondNearest, 0.0));
                edge = max(secondRoot - nearestRoot, 0.0);
                nearestDistance = nearestRoot;
                cellRandom = randomValue;
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = positionInputs.positionCS;
                OUT.positionWS = positionInputs.positionWS;
                OUT.normalWS = normalInputs.normalWS;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.shadowCoord = GetShadowCoord(positionInputs);
                OUT.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float scale = max(_VoronoiScale, 0.01);
                float edge;
                float cellRandom;
                float nearestDistance;
                Voronoi3D(IN.positionOS * scale, edge, cellRandom, nearestDistance);

                float fineEdge;
                float fineRandom;
                float fineDistance;
                Voronoi3D(IN.positionOS * (scale * 2.35) + float3(7.13, 3.71, 11.17), fineEdge, fineRandom, fineDistance);

                float crevice = 1.0 - smoothstep(_CreviceWidth, _CreviceWidth + max(_CreviceSoftness, 0.001), edge);
                float fineCrevice = 1.0 - smoothstep(_CreviceWidth * 0.55, _CreviceWidth * 0.55 + max(_CreviceSoftness * 0.8, 0.001), fineEdge);
                float cellMix = saturate(0.18 + cellRandom * _CellVariation + (fineRandom - 0.5) * _SurfaceMottle * 0.25);

                half3 albedo = lerp(_BaseFleshColor.rgb, _CellFleshColor.rgb, cellMix);
                albedo = lerp(albedo, _CreviceColor.rgb, saturate(crevice * 0.96 + fineCrevice * _SurfaceMottle * 0.35));

                float pocket = 1.0 - smoothstep(_BloodPocketSize, _BloodPocketSize + 0.08, nearestDistance);
                float finePocket = 1.0 - smoothstep(_BloodPocketSize * 0.6, _BloodPocketSize * 0.6 + 0.06, fineDistance);
                albedo = lerp(albedo, _PocketColor.rgb, saturate(pocket * _BloodPocketStrength + finePocket * _SurfaceMottle * 0.2));

                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight(IN.shadowCoord);
                half nDotL = saturate(dot(normalWS, mainLight.direction));
                half mainAttenuation = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                half3 lighting = SampleSH(normalWS) + mainLight.color * nDotL * mainAttenuation;
                half3 color = albedo * lighting;

                float3 halfDirection = SafeNormalize(viewDirWS + mainLight.direction);
                float specPower = lerp(18.0, 112.0, _WetGloss);
                half specular = pow(saturate(dot(normalWS, halfDirection)), specPower) * _Wetness * nDotL * mainAttenuation;
                color += mainLight.color * specular * 0.45;

                #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < lightCount; ++lightIndex)
                {
                    Light light = GetAdditionalLight(lightIndex, IN.positionWS);
                    half ndotl = saturate(dot(normalWS, light.direction));
                    half atten = light.distanceAttenuation * light.shadowAttenuation;
                    color += albedo * light.color * ndotl * atten;
                    float3 additionalHalfDir = SafeNormalize(viewDirWS + light.direction);
                    half additionalSpec = pow(saturate(dot(normalWS, additionalHalfDir)), specPower) * _Wetness * ndotl * atten;
                    color += light.color * additionalSpec * 0.3;
                }
                #endif

                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), max(_PickupRimPower, 0.1));
                float pulse = 0.5 + 0.5 * sin(_Time.y * _PickupPulseSpeed * 6.2831853);
                float pulseFactor = 1.0 - _PickupPulseAmount + pulse * _PickupPulseAmount;
                half3 emission = _GoreEmissionColor.rgb * _GoreEmission;
                emission += _PickupRimColor.rgb * (fresnel * _PickupHighlight * _PickupGlow * pulseFactor);
                color += emission;

                color = MixFog(color, IN.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct ShadowVaryings { float4 positionCS : SV_POSITION; };

            ShadowVaryings ShadowPassVertex(ShadowAttributes IN)
            {
                ShadowVaryings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                positionWS = ApplyShadowBias(positionWS, normalWS, lightDirectionWS);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                #if UNITY_REVERSED_Z
                    OUT.positionCS.z = min(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    OUT.positionCS.z = max(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return OUT;
            }

            half4 ShadowPassFragment(ShadowVaryings IN) : SV_TARGET { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct DepthAttributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct DepthVaryings { float4 positionCS : SV_POSITION; };
            DepthVaryings DepthOnlyVertex(DepthAttributes IN)
            {
                DepthVaryings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }
            half4 DepthOnlyFragment(DepthVaryings IN) : SV_TARGET { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
