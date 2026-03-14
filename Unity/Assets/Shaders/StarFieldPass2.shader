Shader "CinematicShaders/StarFieldPass2"
{
    Properties
    {
        _MainTex ("Star HDR Texture", 2D) = "black" {}
        _ScreenSize ("Screen Size", Vector) = (1920, 1080, 0, 0)
        _InvScreenSize ("Inv Screen Size", Vector) = (0.000521, 0.000926, 0, 0)
        _BloomThreshold ("Bloom Threshold", Float) = 0.08
        _BloomIntensity ("Bloom Intensity", Float) = 0.5
        _DepthThreshold ("Depth Threshold", Float) = 0.0
        _ExposureEV ("Exposure EV", Float) = 0.0
        [Toggle] _EnableTonemapping ("Enable Tonemapping", Int) = 1
        _ExtinctionZenith ("Extinction Zenith", Float) = 1.0
        _ExtinctionHorizon ("Extinction Horizon", Float) = 1.0
        _AtmosphereUp ("Atmosphere Up", Vector) = (0, 1, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        ZWrite Off
        ZTest Always
        Blend One Zero

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5

            #include "UnityCG.cginc"

            struct v2f
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            // Star HDR texture from Pass 1
            Texture2D<float3> _MainTex;
            SamplerState sampler_MainTex;

            // Composite parameters
            float2 _ScreenSize;
            float2 _InvScreenSize;
            float _BloomThreshold;
            float _BloomIntensity;
            float _DepthThreshold;
            float _ExposureEV;
            int _EnableTonemapping;

            // Atmospheric extinction
            float _ExtinctionZenith;
            float _ExtinctionHorizon;
            float3 _AtmosphereUp;

            // ============================================
            // Fullscreen triangle vertex shader
            // ============================================
            v2f vert(uint vertexID : SV_VertexID)
            {
                v2f output;
                float2 uv = float2((vertexID << 1) & 2, vertexID & 2);
                output.position = float4(uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
                output.uv = uv;
                return output;
            }

            // ============================================
            // ACES Filmic Tonemapping
            // ============================================
            float3 aces_filmic(float3 x)
            {
                float a = 2.51;
                float b = 0.03;
                float c = 2.43;
                float d = 0.59;
                float e = 0.14;
                return (x * (a * x + b)) / (x * (c * x + d) + e);
            }

            // ============================================
            // Gaussian Blur (5-tap approximation)
            // ============================================
            static const float Weights[3] = { 0.38774, 0.24477, 0.06136 };
            static const float Offsets[3] = { 0.0, 1.3846153846, 3.2307692308 };

            float3 SampleBloom(float2 uv, float2 direction, float threshold)
            {
                float3 tap = _MainTex.SampleLevel(sampler_MainTex, uv, 0);
                float3 color = max(tap - threshold, 0.0) * Weights[0];

                [unroll]
                for (int i = 1; i < 3; i++)
                {
                    float2 offset = direction * Offsets[i] * _InvScreenSize;

                    tap = _MainTex.SampleLevel(sampler_MainTex, uv + offset, 0);
                    color += max(tap - threshold, 0.0) * Weights[i];

                    tap = _MainTex.SampleLevel(sampler_MainTex, uv - offset, 0);
                    color += max(tap - threshold, 0.0) * Weights[i];
                }

                return color;
            }

            // ============================================
            // Fragment shader
            // ============================================
            float4 frag(v2f input) : SV_Target
            {
                float2 uv = input.uv;

                // Atmospheric extinction based on view angle
                float2 centerOffset = uv - 0.5;
                float distFromCenter = length(centerOffset) * 2.0;
                float t = saturate(distFromCenter);
                t = t * t;
                float extinction = lerp(_ExtinctionZenith, _ExtinctionHorizon, t);

                // Sample base star color with atmospheric extinction
                float3 starColor = _MainTex.Sample(sampler_MainTex, uv) * extinction;

                // Separable Gaussian blur on thresholded values (bright stars only)
                // Extinction applied before bloom to prevent artifacts from dimmed stars
                float3 bloomH = SampleBloom(uv, float2(1.0, 0.0), _BloomThreshold) * extinction;
                float3 bloomV = SampleBloom(uv, float2(0.0, 1.0), _BloomThreshold) * extinction;
                float3 bloom = (bloomH + bloomV) * 0.5;

                // Add bloom contribution
                float3 finalStarColor = starColor + bloom * _BloomIntensity;

                // ACES tonemapping if enabled
                if (_EnableTonemapping > 0)
                {
                    finalStarColor = aces_filmic(finalStarColor);
                    finalStarColor = pow(max(finalStarColor, 0.0), 1.0 / 2.2);
                }

                return float4(finalStarColor, 1.0);
            }
            ENDHLSL
        }
    }
}
