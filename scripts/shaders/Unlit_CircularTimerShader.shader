// Reconstruction of Unlit/CircularTimerShader. AssetRipper's free edition exports only
// opaque stubs, so the original is unrecoverable -- but BattleFillTimer.cs gives
// the exact contract the C# drives:
//
//     image.material = new Material(materials.circularTimer);
//     image.material.SetInt("_FillAxis", 0 or 1);
//     image.material.SetInt("_InvertFill", (int)timerDirection);
//     image.material.SetFloat("_CompletionPercentage", fillPercent);
//     image.material.SetInt("_FillComplete", (time <= 0f) ? 1 : 0);
//
// The same Image carries the skill's sprite (BattleFillTimer.SetImage), so this
// draws the icon AND the cooldown mask over it. The un-elapsed portion is dimmed
// under a translucent slab; when _FillComplete the mask vanishes.
Shader "Unlit/CircularTimerShader"
{
	Properties
	{
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Color) = (1,1,1,1)

		_CompletionPercentage ("Completion", Range(0,1)) = 0
		_FillComplete ("Fill Complete", Int) = 0
		_InvertFill ("Invert Fill", Int) = 0
		_FillAxis ("Fill Axis", Int) = 0

		_StencilComp ("Stencil Comparison", Float) = 8
		_Stencil ("Stencil ID", Float) = 0
		_StencilOp ("Stencil Operation", Float) = 0
		_StencilWriteMask ("Stencil Write Mask", Float) = 255
		_StencilReadMask ("Stencil Read Mask", Float) = 255

		_ColorMask ("Color Mask", Float) = 15
	}

	SubShader
	{
		Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }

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
			Name "Default"
		CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0
			#include "UnityCG.cginc"

			struct appdata_t
			{
				float4 vertex   : POSITION;
				float4 color    : COLOR;
				float2 texcoord : TEXCOORD0;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct v2f
			{
				float4 vertex   : SV_POSITION;
				fixed4 color    : COLOR;
				float2 texcoord : TEXCOORD0;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			sampler2D _MainTex;
			float4 _MainTex_ST;
			fixed4 _Color;

			float _CompletionPercentage;
			int _FillComplete;
			int _InvertFill;
			int _FillAxis;

			v2f vert(appdata_t v)
			{
				v2f OUT;
				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
				OUT.vertex = UnityObjectToClipPos(v.vertex);
				OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
				OUT.color = v.color * _Color;
				return OUT;
			}

			fixed4 frag(v2f IN) : SV_Target
			{
				fixed4 c = tex2D(_MainTex, IN.texcoord) * IN.color;

				// sweep clockwise from 12 o'clock
				float2 d = IN.texcoord - 0.5;
				float t = atan2(d.x, d.y) / 6.28318530718;
				if (t < 0.0) t += 1.0;

				if (_InvertFill != 0) t = 1.0 - t;

				float masked = step(_CompletionPercentage, t);
				if (_FillComplete != 0) masked = 0.0;

				c.rgb = lerp(c.rgb, c.rgb * 0.30, masked);
				c.a   = max(c.a, masked * 0.62);
				return c;
			}
		ENDCG
		}
	}
}
