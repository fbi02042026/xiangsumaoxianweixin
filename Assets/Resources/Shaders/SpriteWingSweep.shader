// 翅膀「根部→羽尖」流光（2027-01-01 新增，对应预览页 licence_aura_preview 的 sweep 层）。
//
// 用法：把翅膀贴图原样贴给一个 SpriteRenderer 作为流光层，sharedMaterial 指本 shader 的材质，
// 叠在翅膀底图之上（同 sortingOrder、兄弟序在后）。加色混合（Blend SrcAlpha One）只往上提亮度，
// 不遮底图。扫光进度 _SweepPos 由脚本按预览页同一套曲线（1.62s 循环 / 1.0s 扫完 / sin 淡入淡出，2027-01-01 提速30%）驱动：
//   d = |uv.x - 0.5| * 2      → 0＝翅根 → 1＝羽尖（整图模式 _TipMode=0）
//   _TipMode=1（左半片，翅根在 u=1）：d = 1 - uv.x；_TipMode=2（右半片，翅根在 u=0）：d = uv.x
//   band = 离 _SweepPos 越近越亮；乘贴图 alpha 保证只亮在羽毛轮廓内。
Shader "PixelAdventure/SpriteWingSweep"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Sweep Tint", Color) = (1, 0.94, 0.82, 1)
        _SweepPos ("Sweep Pos (0=root, 1=tip)", Range(0, 1.4)) = 1.2
        _SweepWidth ("Sweep Band Width", Range(0.02, 0.8)) = 0.34
        _Glow ("Sweep Brightness", Range(0, 3)) = 0
        _CoreWhite ("Core Whiteness", Range(0, 1)) = 0.7
        _TipMode ("Tip Mode (0=full, 1=left half, 2=right half)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Fog { Mode Off }
        Blend SrcAlpha One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float _SweepPos;
            float _SweepWidth;
            float _Glow;
            float _CoreWhite;
            float _TipMode;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 贴图 alpha = 羽毛轮廓遮罩；流光只沿轮廓亮，不溢出到透明区
                fixed4 c = tex2D(_MainTex, i.texcoord);
                float shape = c.a * i.color.a;

                // 翅根（内缘）→ 羽尖的扫光带：整图 d=|u-0.5|*2；左半片 d=1-u；右半片 d=u
                float d = abs(i.texcoord.x - 0.5) * 2.0;
                if (_TipMode > 0.5)
                    d = (_TipMode > 1.5) ? i.texcoord.x : (1.0 - i.texcoord.x);
                float band = saturate(1.0 - abs(d - _SweepPos) / max(_SweepWidth, 0.001));
                band = band * band;                         // 软边，中段最亮

                // 亮芯发白、边缘带款式色
                fixed3 col = lerp(_Color.rgb * i.color.rgb, fixed3(1, 1, 1), saturate(shape * _CoreWhite));
                float a = saturate(shape * band * _Glow);
                return fixed4(col, a);
            }
            ENDCG
        }
    }

    Fallback Off
}
