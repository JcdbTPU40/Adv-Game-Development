#ifndef MINAGI_MAIN_LIGHT_INCLUDED
#define MINAGI_MAIN_LIGHT_INCLUDED

#ifndef SHADERGRAPH_PREVIEW
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#endif

void MainLight_float(float3 WorldPos, out float3 Direction)
{
#ifdef SHADERGRAPH_PREVIEW
    Direction = normalize(float3(0.5, 0.5, 0.5));
#else
    Light mainLight = GetMainLight();
    Direction = mainLight.direction;
#endif
}

#endif