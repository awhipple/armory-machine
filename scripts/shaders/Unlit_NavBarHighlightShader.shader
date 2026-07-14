// Reconstruction of a shader AssetRipper could not export (its free edition
// emits opaque stubs). The original effect is unrecoverable -- its Properties
// block carried no custom inputs, so the motion lived in UVs, vertex data and
// _Time.
//
// What IS known from the scene contract: this backs the "Anim" quad stretched
// over a nav-bar button (Page.shaderAnim), activated when that page has an
// unseen notification ("New log available.") and deactivated when you visit the
// page. It is the persistent "something new here" indicator. The stand-in drew
// a flat light-gray block over the whole button -- unremarkable in light mode,
// but in DARK mode the near-white button label sat on that light block:
// white-on-white, reported by a player within a day of the public release.
//
// The reconstruction: a slowly pulsing INVERTED frame around the button's edge.
// Invert (the same OneMinusDstColor blend as our FlipTextShader) is the
// theme-neutral choice -- it darkens a light theme and lightens a dark one, so
// it can never collide with either palette. A frame rather than a fill keeps
// the button's label untouched while it pulses. The serialized vertex tint
// (0.397 gray) is honoured as the effect's intensity, so the original scene
// data still means something.
//
// This is authorship, not restoration -- the original animation is lost.
Shader "Unlit/NavBarHighlightShader"
{
	Properties
	{
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Color) = (1,1,1,1)

		_StencilComp ("Stencil Comparison", Float) = 8
		_Stencil ("Stencil ID", Float) = 0
		_StencilOp ("Stencil Operation", Float) = 0
		_StencilWriteMask ("Stencil Write Mask", Float) = 255
		_StencilReadMask ("Stencil Read Mask", Float) = 255

		_ColorMask ("Color Mask", Float) = 15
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
		// out = lerp(dst, 1-dst, coverage): the photographic negative of whatever
		// is behind, faded by coverage. Legible on any background by construction.
		Blend OneMinusDstColor OneMinusSrcAlpha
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
				// Distance to the nearest quad edge in UV space; a soft frame over
				// the outer ~12% of the button. The quad is sprite-less, so UVs span
				// the full rect and _MainTex is Unity's white fallback -- unused.
				float2 d = min(IN.texcoord, 1.0 - IN.texcoord);
				float frame = 1.0 - smoothstep(0.06, 0.14, min(d.x, d.y));
				// Slow breathe (~0.6 Hz), never fully off so the indicator can't be
				// missed between pulses.
				float pulse = 0.55 + 0.45 * sin(_Time.y * 4.0);
				// Serialized tint (0.397 gray) sets the maximum invert strength.
				float coverage = frame * pulse * IN.color.r * IN.color.a;
				return fixed4(coverage, coverage, coverage, coverage);
			}
		ENDCG
		}
	}
}
