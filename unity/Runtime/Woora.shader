// Unlit, transparent. Works in the built-in pipeline and in URP. One mesh holds a whole figure, and one texture all its pictures.
Shader "Woora/Layer"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Atlas page", 2D) = "white" {}
        [HideInInspector] _StencilComp ("Mask test", Float) = 8
        [HideInInspector] _StencilOp ("Mask write", Float) = 0
        [HideInInspector] _ColorMask ("Colour mask", Float) = 15
        [HideInInspector] _SrcBlend ("Colour of the layer", Float) = 5
        [HideInInspector] _DstBlend ("Colour below", Float) = 10
        [HideInInspector] _SrcAlpha ("Alpha of the layer", Float) = 1
        [HideInInspector] _DstAlpha ("Alpha below", Float) = 10
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest LEqual ColorMask [_ColorMask]
        Blend [_SrcBlend] [_DstBlend], [_SrcAlpha] [_DstAlpha]
        Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp [_StencilComp] Pass [_StencilOp] }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ SKEL_MASK SKEL_BLEND
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            // clip.xy is this point in the picture that clips, or x = -1 for none. clip.zw runs from 0 to 1 over the clipped picture.
            // With SKEL_BLEND, colours come out multiplied by alpha, and 8 more in clip.x marks a layer that adds its light: it comes out with alpha 0, so it covers nothing.
            // glow.a below 1 marks a layer that is seen outside of that picture: a half, or 0 if it adds. clip.xy may then lie anywhere, and clip.zw runs from 0 to 1 over the picture that clips.
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float4 clip : TEXCOORD1; fixed4 glow : TEXCOORD2; };
            struct v2f { float4 pos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float4 clip : TEXCOORD1;
                #ifdef SKEL_BLEND
                half covers : TEXCOORD2;
                #endif
                half4 glow : TEXCOORD3; // added to the colour. a: 1 if the layer is seen outside of the picture that clips
            };
            v2f vert (appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.clip = v.clip; o.color = v.color; o.glow = half4(v.glow.rgb, 1 - step(0.75, v.glow.a));
                #ifdef SKEL_BLEND
                half adds = o.glow.a > 0.5 ? 1 - step(0.25, v.glow.a) : step(4, v.clip.x);
                o.covers = 1 - adds; if (o.glow.a < 0.5) o.clip.x -= 8 * adds;
                #endif
                #ifndef UNITY_COLORSPACE_GAMMA
                o.color.rgb = GammaToLinearSpace(o.color.rgb); // Unity converts material colours by itself, but not vertex colours
                o.glow.rgb = GammaToLinearSpace(o.glow.rgb);
                #endif
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv);
                #ifdef SKEL_MASK
                clip(c.a - 0.5); return c;
                #else
                float2 dx = ddx(i.clip.xy), dy = ddy(i.clip.xy);
                UNITY_BRANCH if (i.clip.x > -0.5 || i.glow.a > 0.5)
                {
                    // the clipping layer's mesh reaches past the clipped picture, into its neighbours on the page, and a layer seen outside reaches past the picture that clips
                    half mask = all(abs(i.clip.zw - 0.5) <= 0.5) ? tex2Dgrad(_MainTex, i.clip.xy, dx, dy).a : 0;
                    c.a *= i.glow.a > 0.5 ? 1 - mask : mask;
                }
                #ifdef SKEL_BLEND
                c *= i.color; c.rgb = saturate(c.rgb + i.glow.rgb); return half4(c.rgb * c.a, c.a * i.covers);
                #else
                c *= i.color; c.rgb += i.glow.rgb; return c;
                #endif
                #endif
            }
            ENDCG
        }
    }
}
