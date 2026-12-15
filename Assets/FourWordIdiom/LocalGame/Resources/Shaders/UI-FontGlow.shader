// UI 字体「描边 + 外发光」（给 legacy uGUI Text 用）
//
// 效果结构（从外到内，和美术给的参考图一致）：
//   1. 外层柔光晕：暖橙、宽而软的衰减；
//   2. 中层描边：深橙棕实心带（不是 Outline 组件的 4 向复制，边缘更圆）；
//   3. 内层字身：顶部亮、底部沉的竖向渐变。
//
// 原理：动态字体图集是 Alpha8 位图（没有 SDF/MDF），做不了真模糊，
// 所以用「多方向膨胀 + 幂次衰减」近似高斯：
//   - 描边 = 以字身为起点，在 _OutlineWidth 半径上做 8 向膨胀（实心带）；
//   - 光晕 = 3 个环（0.35 / 0.70 / 1.00 半径）加权叠加，做平滑衰减；
//   - 光晕和描边都不会盖住字身，最后按 over 方式合成。
//
// 注意：
//   1. 采样半径以图集 texel 计。采样会越过字形边界读到相邻字，所以字体导入设置里的
//      characterPadding 必须大于等于光晕半径，否则会看到相邻字的「串影」。
//      本项目 StageFonts/*.ttf 已把 characterPadding 调到 24，对应 _GlowWidth ≤ 24。
//   2. 运行时必须把动态字体的图集贴图绑到 _MainTex，否则全白（见 UIUtilities.EnableFontGlow）。
Shader "UI/FontGlow"
{
    Properties
    {
        _MainTex ("Font Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _OutlineColor ("描边颜色", Color) = (0.647, 0.361, 0.098, 1)
        _OutlineWidth ("描边宽度(texel)", Range(0, 12)) = 3

        _GlowColor ("光晕颜色", Color) = (1, 0.902, 0.690, 0.82)
        _GlowWidth ("光晕半径(texel)", Range(0, 40)) = 12.59
        _GlowPower ("光晕衰减", Range(0.5, 4)) = 0.5
        _GlowIntensity ("光晕强度", Range(0, 3)) = 0.13

        _GradientBottom ("底部渐变色", Color) = (1, 0.888, 0.42, 1)
        _GradientStrength ("渐变强度", Range(0, 1)) = 1
        _GradientMinY ("渐变下界(Y)", Float) = -50
        _GradientMaxY ("渐变上界(Y)", Float) = 50

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "FONT_GLOW"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                float  localY        : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            fixed4 _OutlineColor;
            float _OutlineWidth;
            fixed4 _GlowColor;
            float _GlowWidth;
            float _GlowPower;
            float _GlowIntensity;
            fixed4 _GradientBottom;
            float _GradientStrength;
            float _GradientMinY;
            float _GradientMaxY;
            float4 _ClipRect;

            v2f vert (appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                o.localY = v.vertex.y;   // RectTransform 局部坐标，用来做竖向渐变
                return o;
            }

            // 8 方向采样求和：方向向量写死，避免逐像素算三角函数
            half Sum8 (float2 uv, float2 r)
            {
                half s = 0;
                s += tex2D(_MainTex, uv + r * float2( 1.0,     0.0)).a;
                s += tex2D(_MainTex, uv + r * float2(-1.0,     0.0)).a;
                s += tex2D(_MainTex, uv + r * float2( 0.0,     1.0)).a;
                s += tex2D(_MainTex, uv + r * float2( 0.0,    -1.0)).a;
                s += tex2D(_MainTex, uv + r * float2( 0.7071,  0.7071)).a;
                s += tex2D(_MainTex, uv + r * float2(-0.7071,  0.7071)).a;
                s += tex2D(_MainTex, uv + r * float2( 0.7071, -0.7071)).a;
                s += tex2D(_MainTex, uv + r * float2(-0.7071, -0.7071)).a;
                return s;
            }

            // 8 方向膨胀（取最大值），用于描边：保证描边是中空的实心带
            half Dilate8 (float2 uv, float2 r)
            {
                half m = 0;
                m = max(m, tex2D(_MainTex, uv + r * float2( 1.0,     0.0)).a);
                m = max(m, tex2D(_MainTex, uv + r * float2(-1.0,     0.0)).a);
                m = max(m, tex2D(_MainTex, uv + r * float2( 0.0,     1.0)).a);
                m = max(m, tex2D(_MainTex, uv + r * float2( 0.0,    -1.0)).a);
                m = max(m, tex2D(_MainTex, uv + r * float2( 0.7071,  0.7071)).a);
                m = max(m, tex2D(_MainTex, uv + r * float2(-0.7071,  0.7071)).a);
                m = max(m, tex2D(_MainTex, uv + r * float2( 0.7071, -0.7071)).a);
                m = max(m, tex2D(_MainTex, uv + r * float2(-0.7071, -0.7071)).a);
                return m;
            }

            // 圆盘采样求平均（4 环 × 8 方向 = 32 采样），近似高斯模糊，用于光晕
            half BlurDisc (float2 uv, float2 r)
            {
                half s = 0;
                s += Sum8(uv, r * 0.25);
                s += Sum8(uv, r * 0.50);
                s += Sum8(uv, r * 0.75);
                s += Sum8(uv, r * 1.00);
                return s * (1.0 / 32.0);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 uv    = i.texcoord;
                float2 texel = _MainTex_TexelSize.xy;

                // 字身（图集是 Alpha8，rgb 不可信，只用 a）
                half glyphA = tex2D(_MainTex, uv).a;

                #ifdef UNITY_UI_ALPHACLIP
                clip(glyphA - 0.001);
                #endif

                // ---------- 描边：以内圈 0.55 半径补一圈，边缘更圆润 ----------
                half outlineA = glyphA;
                if (_OutlineWidth > 0.001)
                {
                    outlineA = max(outlineA, Dilate8(uv, texel * _OutlineWidth));
                    outlineA = max(outlineA, Dilate8(uv, texel * _OutlineWidth * 0.55) * 0.995);
                }

                // ---------- 光晕：圆盘求平均后再幂次衰减，出柔和外扩 ----------
                half glowA = 0;
                if (_GlowWidth > 0.001)
                {
                    half blur = BlurDisc(uv, texel * _GlowWidth);
                    glowA = pow(saturate(blur), _GlowPower) * _GlowIntensity;
                }
                glowA = saturate(glowA * _GlowColor.a);

                // ---------- 竖向渐变：顶部亮、底部沉 ----------
                float gt   = saturate((i.localY - _GradientMinY) / max(1e-4, _GradientMaxY - _GradientMinY));
                float3 tint = lerp(_GradientBottom.rgb, float3(1, 1, 1), saturate(gt * _GradientStrength + (1 - _GradientStrength)));

                half3 fillRGB = i.color.rgb * tint;             // 字身色（Text.color）
                half3 outRGB  = _OutlineColor.rgb * tint;       // 描边色也跟着渐变，底部更深

                // ---------- over 合成：光晕 → 描边 → 字身 ----------
                half3 rgb = _GlowColor.rgb;
                half  a   = glowA;

                rgb = lerp(rgb, outRGB, outlineA);
                a   = outlineA + a * (1 - outlineA);

                rgb = lerp(rgb, fillRGB, glyphA);
                a   = glyphA + a * (1 - glyphA);

                fixed4 col = fixed4(rgb, saturate(a) * i.color.a);

                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - 0.001);
                #endif

                return col;
            }
            ENDCG
        }
    }
}
