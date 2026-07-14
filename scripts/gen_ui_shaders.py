#!/usr/bin/env python3
"""
Regenerate stand-in shaders for the ones AssetRipper couldn't export.

The free edition emits "//DummyShaderTextExporter" stubs: opaque, no alpha, no
vertex tint. Every stub's Properties block is just the common UI set, so the
original effect logic (driven by UVs, vertex data and _Time) is unrecoverable.

What we CAN restore is correct UI semantics -- alpha blending and vertex-color
tint -- which is what makes text legible and quads the right color. Effects like
progress-bar fill are done by Unity's Image geometry (fillAmount), not the
shader, so they come back for free.

Reads the shader NAMES from the pristine export and writes one file per shader
into scripts/shaders/. UI_Fast-Default is hand-maintained and skipped; so is
UI/Particles/Hidden, which is meant to draw nothing.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
EXPORT = ROOT / "unity-project/ExportedProject/Assets/Shader"
OUT = ROOT / "scripts/shaders"

# Hand-maintained: UI_Fast-Default (the workhorse UI shader) and
# Unlit_StaticShader (reconstructed procedural noise). UI_Particles_Hidden draws
# nothing by design, so its stub is harmless.
SKIP = {
    "UI_Fast-Default.shader",
    "UI_Particles_Hidden.shader",
    "Unlit_StaticShader.shader",
    "Unlit_FillTimerShader.shader",
    "Unlit_CircularTimerShader.shader",
    "Unlit_EndBattleMosaic.shader",
    # Reconstructed invert-the-background blend so the "5/15" bar readouts stay
    # legible over both the dark track and the light fill (ProgressBarView stores
    # them dark-gray and never recolors them; the whiteness lived in this shader).
    "Unlit_FlipTextShader.shader",
    # Reconstructed pulsing inverted frame: the nav-bar "new log" indicator.
    # The flat stand-in read as white-on-white in dark mode.
    "Unlit_NavBarHighlightShader.shader",
}

TEMPLATE = '''// Stand-in for a shader AssetRipper could not export (its free edition emits
// opaque stubs; ShaderExportMode:Decompile is a premium feature). The original
// effect is unrecoverable -- its Properties block carried no custom inputs, so
// the logic lived in UVs, vertex data and _Time.
//
// This restores correct UI semantics: alpha blend + vertex-color tint. Text
// becomes legible, quads take their real colors, and Image.fillAmount-driven
// bars work because that fill is geometry, not shader.
Shader "{name}"
{{
\tProperties
\t{{
\t\t[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {{}}
\t\t_Color ("Tint", Color) = (1,1,1,1)

\t\t_StencilComp ("Stencil Comparison", Float) = 8
\t\t_Stencil ("Stencil ID", Float) = 0
\t\t_StencilOp ("Stencil Operation", Float) = 0
\t\t_StencilWriteMask ("Stencil Write Mask", Float) = 255
\t\t_StencilReadMask ("Stencil Read Mask", Float) = 255

\t\t_ColorMask ("Color Mask", Float) = 15
\t}}

\tSubShader
\t{{
\t\tTags
\t\t{{
\t\t\t"Queue" = "Transparent"
\t\t\t"IgnoreProjector" = "True"
\t\t\t"RenderType" = "Transparent"
\t\t\t"PreviewType" = "Plane"
\t\t\t"CanUseSpriteAtlas" = "True"
\t\t}}

\t\tStencil
\t\t{{
\t\t\tRef [_Stencil]
\t\t\tComp [_StencilComp]
\t\t\tPass [_StencilOp]
\t\t\tReadMask [_StencilReadMask]
\t\t\tWriteMask [_StencilWriteMask]
\t\t}}

\t\tCull Off
\t\tLighting Off
\t\tZWrite Off
\t\tZTest [unity_GUIZTestMode]
\t\tBlend SrcAlpha OneMinusSrcAlpha
\t\tColorMask [_ColorMask]

\t\tPass
\t\t{{
\t\t\tName "Default"
\t\tCGPROGRAM
\t\t\t#pragma vertex vert
\t\t\t#pragma fragment frag
\t\t\t#pragma target 2.0

\t\t\t#include "UnityCG.cginc"

\t\t\tstruct appdata_t
\t\t\t{{
\t\t\t\tfloat4 vertex   : POSITION;
\t\t\t\tfloat4 color    : COLOR;
\t\t\t\tfloat2 texcoord : TEXCOORD0;
\t\t\t\tUNITY_VERTEX_INPUT_INSTANCE_ID
\t\t\t}};

\t\t\tstruct v2f
\t\t\t{{
\t\t\t\tfloat4 vertex   : SV_POSITION;
\t\t\t\tfixed4 color    : COLOR;
\t\t\t\tfloat2 texcoord : TEXCOORD0;
\t\t\t\tUNITY_VERTEX_OUTPUT_STEREO
\t\t\t}};

\t\t\tsampler2D _MainTex;
\t\t\tfloat4 _MainTex_ST;
\t\t\tfixed4 _Color;
\t\t\t// Unity sets this to (1,1,1,0) for an alpha-only texture (a font atlas),
\t\t\t// whose glyphs live in ALPHA with RGB=0. Omit it and every Text on this
\t\t\t// material draws pure black regardless of its colour.
\t\t\tfixed4 _TextureSampleAdd;

\t\t\tv2f vert(appdata_t v)
\t\t\t{{
\t\t\t\tv2f OUT;
\t\t\t\tUNITY_SETUP_INSTANCE_ID(v);
\t\t\t\tUNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
\t\t\t\tOUT.vertex = UnityObjectToClipPos(v.vertex);
\t\t\t\tOUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
\t\t\t\tOUT.color = v.color * _Color;
\t\t\t\treturn OUT;
\t\t\t}}

\t\t\tfixed4 frag(v2f IN) : SV_Target
\t\t\t{{
\t\t\t\treturn (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;
\t\t\t}}
\t\tENDCG
\t\t}}
\t}}
}}
'''


def main() -> int:
    if not EXPORT.is_dir():
        sys.exit(f"missing {EXPORT} -- run ./rebuild.sh")
    OUT.mkdir(parents=True, exist_ok=True)
    n = 0
    for src in sorted(EXPORT.glob("*.shader")):
        if src.name in SKIP:
            print(f"  skip {src.name}")
            continue
        m = re.search(r'Shader\s+"([^"]+)"', src.read_text(errors="ignore"))
        if not m:
            print(f"  ?? no Shader name in {src.name}", file=sys.stderr)
            continue
        (OUT / src.name).write_text(TEMPLATE.format(name=m.group(1)))
        print(f"  wrote {src.name:36s} -> {m.group(1)}")
        n += 1
    print(f"\n  {n} stand-in shaders")
    return 0


if __name__ == "__main__":
    sys.exit(main())
