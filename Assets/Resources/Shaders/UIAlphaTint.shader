// 纯色轮廓层：只取贴图 alpha 当遮罩，颜色完全用顶点色（Image.color）——用于「金边」这类描边副本。
//
// 为什么不能用 UI/Default + UnityEngine.UI.Outline：默认 UI shader 是「贴图 RGB × 顶点色」，
// 描边副本染金后，蓝色身体乘金变绿、深色描边乘金还是黑，出来的是一条错色的重影而不是金边。
// 这里直接丢掉贴图 RGB，轮廓内一律画成顶点色，换帧（序列帧）时同一张贴图 alpha 就是轮廓，自动跟帧。
Shader "PixelAdventure/UI/AlphaTint"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        // 轮廓阈值：alpha 低于下界算透明、高于上界算轮廓内，中间窄带做抗锯齿
        _AlphaCut ("Alpha Cut (lo/hi)", Vector) = (0.08, 0.38, 0, 0)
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
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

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
            float4 _AlphaCut;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed a = tex2D(_MainTex, i.texcoord).a;
                fixed mask = smoothstep(_AlphaCut.x, _AlphaCut.y, a);
                return fixed4(i.color.rgb, mask * i.color.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
