// Unlit, transparent. Works in the built-in pipeline and in URP. One mesh holds a whole figure, and one texture all its pictures.
Shader "Skel2D/Layer"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Atlas page", 2D) = "white" {}
        [HideInInspector] _StencilComp ("Mask test", Float) = 8
        [HideInInspector] _StencilOp ("Mask write", Float) = 0
        [HideInInspector] _ColorMask ("Colour mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest LEqual ColorMask [_ColorMask]
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp [_StencilComp] Pass [_StencilOp] }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ SKEL_MASK
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            // clip.xy is this point in the picture that clips, or x = -1 for none. clip.zw runs from 0 to 1 over the clipped picture.
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float4 clip : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float4 clip : TEXCOORD1; };
            v2f vert (appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.clip = v.clip; o.color = v.color;
                #ifndef UNITY_COLORSPACE_GAMMA
                o.color.rgb = GammaToLinearSpace(o.color.rgb); // Unity converts material colours by itself, but not vertex colours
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
                UNITY_BRANCH if (i.clip.x > -0.5)
                {
                    // the clipping layer's mesh reaches past the clipped picture, into its neighbours on the page
                    c.a *= all(abs(i.clip.zw - 0.5) <= 0.5) ? tex2Dgrad(_MainTex, i.clip.xy, dx, dy).a : 0;
                }
                return c * i.color;
                #endif
            }
            ENDCG
        }
    }
}
