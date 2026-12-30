#include "Arena_Shader_RangeProjection.cginc"

Texture2D<float> _TavernFurniture;
Texture2D<float> _TavernMoving;
float4 _TavernShadowParams; // map width, strength, edge width in texels, receiver bias

// Compare first, then interpolate coverage. Filtering heights creates false shadows
// between a tabletop and the floor and causes thin rotating rings to flicker.
float TavernShadow(float3 world, float3 normal)
{
    float upper = step(4.28, world.y);
    float height = world.y - 4.4 * upper;
    float facing = smoothstep(.14, .68, normalize(normal).y);
    UNITY_BRANCH if (height > 2.9 || facing <= 0 || _TavernShadowParams.y <= 0) return 0;
    float2 pixels = TavernShadowUV(world, upper) * _TavernShadowParams.x;
    float2 delta = frac(pixels) - .5;
    int2 centre = int2(floor(pixels));
    float3 wx = max(0, _TavernShadowParams.z - abs(float3(-1, 0, 1) - delta.x));
    float3 wy = max(0, _TavernShadowParams.z - abs(float3(-1, 0, 1) - delta.y));
    wx /= dot(wx, float3(1,1,1));
    wy /= dot(wy, float3(1,1,1));
    float shadow = 0;
    float receiver = height + _TavernShadowParams.w + .022 * (1-facing);
    [unroll] for (int y = 0; y < 3; ++y)
    {
        [unroll] for (int x = 0; x < 3; ++x)
        {
            int3 tap = int3(centre + int2(x-1,y-1), 0);
            float blocker = max(_TavernFurniture.Load(tap), _TavernMoving.Load(tap));
            shadow += wx[x] * wy[y] * step(receiver, blocker);
        }
    }
    return smoothstep(.06, .94, shadow) * facing * _TavernShadowParams.y;
}
