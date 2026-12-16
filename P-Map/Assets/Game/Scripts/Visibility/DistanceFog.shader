// Niebla radial de pantalla completa (DistanceFog.cs). Independiente de la luz: solo mira la distancia.
// Por cada píxel: profundidad → posición en espacio de cámara → distancia radial a la cámara → mezcla con el color de niebla.
Shader "Hidden/ProcGen/DistanceFog"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "DistanceFog"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _FogRange;     // x = inicio (m), y = 1 / (fin - inicio)
            float4 _FogColorLin;  // color de niebla en lineal
            float4 _FogFrustum;   // x = tan(medio FOV horizontal), y = tan(medio FOV vertical)
            float4 _FogSoft;      // x = desenfoque máximo (píxeles), y = desaturación máxima

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                // Posición del píxel en espacio de cámara: rayo por el píxel (z = 1) × profundidad lineal.
                // La distancia radial es la misma que en espacio mundo (la cámara no escala).
                float eye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float3 posVS = float3((uv * 2.0 - 1.0) * _FogFrustum.xy, 1.0) * eye;
                float dist = length(posVS);

                float fog = saturate((dist - _FogRange.x) * _FogRange.y);

                // Lejos se pierde definición: las siluetas se difuminan (4 muestras en diagonal, más separadas cuanto más
                // niebla) y el color se apaga antes de que lo cubra la niebla. Cerca (fog = 0) queda igual.
                float r = fog * _FogSoft.x;
                if (r > 0.05)
                {
                    float2 t = _BlitTexture_TexelSize.xy * r;
                    half3 blur = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2( t.x,  t.y)).rgb
                               + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-t.x,  t.y)).rgb
                               + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2( t.x, -t.y)).rgb
                               + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + float2(-t.x, -t.y)).rgb;
                    col.rgb = lerp(col.rgb, blur * 0.25, saturate(fog * 1.5));
                }
                half luma = dot(col.rgb, half3(0.2126, 0.7152, 0.0722));
                col.rgb = lerp(col.rgb, luma.xxx, fog * _FogSoft.y);

                col.rgb = lerp(col.rgb, _FogColorLin.rgb, fog);
                return col;
            }
            ENDHLSL
        }
    }
}
