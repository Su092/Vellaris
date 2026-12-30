float4 _TavernFixtures[21];

TextureCubeArray<float> _TavernVisibility;
SamplerState sampler_TavernVisibility;

float visibleFrom(float3 d, float3 n, float id)
{
    // Offset the receiver by one texel at the sample distance to avoid self-shadow on grazing floors.
    float3 v = -d + n * max(.012, .007 * length(d));
    float block = _TavernVisibility.SampleLevel(sampler_TavernVisibility, float4(v, id), 0);
    return step(length(v), block + .011);
}
float shadeKey(float3 p, float3 n, float4 l, float id, float floorY)
{
    float3 d = l.xyz-p;
    float h = max(.01, d.y);
    float2 uv = .5-d.xz*(.30043/h);

    float radial = length(d.xz)/(l.w*clamp((h+.32)/(l.y-floorY+.32), .62, 1));
    float nd = dot(normalize(d), n);
    float cone = step(max(abs(uv.x-.5), abs(uv.y-.5)), .498)*step(.02, d.y)*step(floorY-.12, p.y);
    float level = .74*TavernBand(1-radial, 0)+.26*TavernBand(1-radial, .32);
    if (id == 4)
    {
        float2 door = abs(p.xz-float2(-.68, -8.82))/float2(2.54, 3.46);
        level = .794*(1-TavernBand(dot(door*door, door*door), 1));
    }
    if (id == 0)
    {
        float2 hall = abs(p.xz-float2(-.64, -1.12))/float2(5.24, 6.71);
        level = .794*(1-TavernBand(dot(hall*hall, hall*hall), 1));
    }
    float amount = cone * level * TavernBand(nd, .15);
    UNITY_BRANCH if (amount <= 0) return 0;
    return amount * visibleFrom(d, n, id);
}
float accent(float3 p, float3 n, int id)
{
    float4 fixture = _TavernFixtures[id];
    float3 d = fixture.xyz - p;
    float amount = TavernBand(1-length(d)/fixture.w, .0)*TavernBand(dot(n, normalize(d)), .09);
    UNITY_BRANCH if (amount <= 0) return 0;
    return amount * visibleFrom(d, n, id);
}

float3 TavernInterior(float3 p, float3 n, float3 paint, float night)
{
    n = normalize(n);
    // Only the strongest fixture contributes to each cel band.
    float key = 0;
    key = max(key, shadeKey(p, n, _TavernFixtures[0], 0, 0));
    key = max(key, shadeKey(p, n, _TavernFixtures[1], 1, 0));
    key = max(key, shadeKey(p, n, _TavernFixtures[2], 2, 0));
    key = max(key, shadeKey(p, n, _TavernFixtures[3], 3, 0));
    key = max(key, shadeKey(p, n, _TavernFixtures[4], 4, 0));
    key = max(key, shadeKey(p, n, _TavernFixtures[5], 5, 4.4));
    key = max(key, shadeKey(p, n, _TavernFixtures[6], 6, 4.4));
    key = max(key, shadeKey(p, n, _TavernFixtures[7], 7, 4.4));

    float local = 0;
    local = max(local, accent(p, n, 8));
    local = max(local, accent(p, n, 9));
    local = max(local, accent(p, n, 10));
    local = max(local, accent(p, n, 11));
    local = max(local, accent(p, n, 12));
    local = max(local, accent(p, n, 13));
    local = max(local, accent(p, n, 14));
    local = max(local, accent(p, n, 15));
    local = max(local, accent(p, n, 16));
    local = max(local, accent(p, n, 17));
    local = max(local, accent(p, n, 18));

    float fire = accent(p, n, 19);
    float portal = accent(p, n, 20);
    float hemi = TavernBand(dot(n, normalize(float3(-.42, .76, .41))), .14);
    float3 ambient = lerp(float3(.27, .31, .52), float3(.493, .55, .77), hemi*.91+.055);
    ambient *= lerp(1.065, .95, night);
    float power = max(key, local*.62*smoothstep(.04, .42, p.y));
    float wall = step(.88, max(abs(n.x), abs(n.z)))*smoothstep(.4, 2.3, p.y);

    float up = smoothstep(.06, .7, n.y);
    float side = smoothstep(-.65, -.1, n.y)*(1-up);
    float low = 1-smoothstep(.65, 1.85, p.y);
    float cover = up+side*(.045+.38*low);
    power *= cover;
    // The two entrance lights share a single wash on the doorway.
    float2 paired = abs(p.xz-float2(-.69, -9.0));
    float entry = step(paired.x, 2.6)*step(paired.y, 2.88)*step(p.y, 2.95);
    float spill = local*entry*up;
    power = max(power, spill*.51);
    float surround = (1-smoothstep(1.22, 2.55, paired.x))*(1-smoothstep(1.8, 2.7, p.y))*step(p.z, -9.14);
    power = lerp(power, .315*surround, side*step(p.z, -9.14)*step(abs(p.x+.69), 3.8));

    float aislePost = step(abs(p.z+1.82), 1.18)*step(abs(p.x+.5), 2.48)*step(p.y, 2.15);
    power = max(power, aislePost*local*(.2*side+.54*up));
    ambient += side*float3(.025, .016, .012);

    power *= 1-.17*step(p.y, .06);
    // Restrict hearth illumination to the opening, even near thin walls.
    float3 hearthDelta = p - _TavernFixtures[19].xyz;
    float forward = -hearthDelta.z;
    float opening = TavernBand(forward+.09, .52*abs(hearthDelta.x)+.72*max(0, hearthDelta.y));
    fire *= opening*(.51+.49*TavernBand(2.04, length(hearthDelta)))*(1-.78*wall);
    portal *= (1-.78*wall)*smoothstep(-.38, .02, n.y);
    // One broad overhead key across all five trusses.
    float range = step(p.x, -9.5);
    float aisle = 1-smoothstep(2.35, 6.9, abs(p.z+.32));
    ambient += range*(.225+.135*hemi)*float3(.93, .914, 1.04);
    power = max(power, range*(.11+.19*aisle)*TavernBand(dot(n, normalize(float3(.56, 1, -.2))), .08));
    float3 warm = lerp(float3(.71, .54, .57), float3(1.014, .87, .786), hemi);
    float3 tone = lerp(ambient*.90, warm*.78, power);
    tone += range*float3(.062, .063, .064);

    float floorMask = range*step(p.y, .06);
    float3 floorLight = lerp(float3(.674, .704, .88), float3(.81, .811, .935), aisle);
    tone = lerp(tone, floorLight, floorMask);
    tone += range*(1-floorMask)*float3(.088, .066, .034)*TavernBand(dot(n, normalize(float3(.4, 1, -.22))), .21);

    tone = lerp(tone, float3(1.14, .756, .55), fire*.74);
    tone = lerp(tone, float3(.78, .76, 1.16), portal*.52);
    return paint*tone + range*float3(.022, .021, .031)+ float3(.040, .019, .006)*power+float3(.092, .036, .008)*fire+.014;
}
