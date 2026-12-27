// カメラ映像から人（または顔）だけを切り抜いて表示する。ClothesFitter が値を設定する。
Shader "Custom/HeadCutout"
{
  Properties
  {
    [PerRendererData] _MainTex ("Camera", 2D) = "white" {}
    _MaskTex ("Person Mask", 2D) = "white" {}
  }
  SubShader
  {
    Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
    Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
    Blend SrcAlpha OneMinusSrcAlpha

    Pass
    {
      CGPROGRAM
      #pragma vertex vert
      #pragma fragment frag
      #include "UnityCG.cginc"

      struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
      struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

      sampler2D _MainTex, _MaskTex;
      float4 _UVRect, _LineP, _LineN, _HeadC;
      float _Aspect, _HeadR, _Feather, _Threshold, _FlipMaskY, _UseMask;

      v2f vert(appdata v)
      {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        o.color = v.color;
        return o;
      }

      fixed4 frag(v2f i) : SV_Target
      {
        fixed4 col = tex2D(_MainTex, i.uv) * i.color;

        // 画面上の位置（0〜1、下が0）
        float2 s = (i.uv - _UVRect.xy) / _UVRect.zw;
        float2 p = float2(s.x * _Aspect, s.y);
        float f = max(_Feather, 0.0001);

        // 首の線より上、かつ頭の円の内側
        float a = smoothstep(-f, f, dot(p - _LineP.xy, _LineN.xy));
        a *= 1.0 - smoothstep(_HeadR - f, _HeadR + f, distance(p, _HeadC.xy));

        if (_UseMask > 0.5)
        {
          float2 m = float2(s.x, _FlipMaskY > 0.5 ? 1.0 - s.y : s.y);
          a *= smoothstep(_Threshold - 0.2, _Threshold + 0.2, tex2D(_MaskTex, m).r);
        }

        col.a = a;
        return col;
      }
      ENDCG
    }
  }
}
