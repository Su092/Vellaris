#ifndef ARENA_CLOUD_SHAPES
#define ARENA_CLOUD_SHAPES

// One long windward point, two broken terraces and a low trailing edge.
// Positive inside. The same shape is used for the cloud sea below the cliffs.
float CloudCut(float x, float y, float seed)
{
    float slope = -.13 + .41 * seed;
    y -= x * slope;
    float lean = .12 + .24*seed;
    float peak = .21 - .47*seed;
    float shoulder = min(.53 - .22*seed, .98 - abs(x + lean)*1.66);
    float crest = min(.77 + .16*seed, 1.46 - abs(x-peak)*(3.8-1.1*seed));
    float tip = min(.22,.75 - abs(x-.49)*2.08);
    float top = max(max(crest,shoulder),max(tip,.105-.085*abs(x)));
    float bottom = max(-.37 + .093*abs(x),max(-.53-x*.62,x*.47-.49));
    bottom += .11*saturate((x+peak)*14.);
    return min(min(top-y,y-bottom),(1.-abs(x))*1.3);
}

// One continuous sky clock. Each phase holds for nine seconds, then eases
// over seven. Integrating the speed curve prevents jumps when wind picks up.
// x = cloud cover, y = gust strength, z = distance travelled in turns.
float3 SkyWeather(float seconds)
{
    float loops = floor(seconds/48.);
    float local = seconds - 48.*loops;
    float stage = floor(local/16.);
    float age = local - stage*16.;
    float f = saturate((age-9.)/7.);
    float ease = f*f*(3.-2.*f);
    float integral = 7.*f*f*f*(1.-.5*f);
    const float3 fair = float3(0.,0.,.00110);
    const float3 thick = float3(1.,0.,.00162);
    const float3 wind = float3(.4,1.,.00357);
    float3 a = stage<1. ? fair : (stage<2. ? thick : wind);
    float3 b = stage<1. ? thick : (stage<2. ? wind : fair);
    float turnsMoved = loops*16.*(fair.z+thick.z+wind.z);
    if (stage>=1.) turnsMoved += fair.z*12.5+thick.z*3.5;
    if (stage>=2.) turnsMoved += thick.z*12.5+wind.z*3.5;
    turnsMoved += age*a.z + integral*(b.z-a.z);
    return float3(lerp(a.xy,b.xy,ease),frac(turnsMoved));
}

// Each bank wraps around the panorama. Keep the entire silhouette inside the
// cell even at maximum width so the seam remains invisible as the clouds grow.
float CloudBank(float turn, float height, float count, float seed, float aa, float3 weather)
{
    float lane = frac(turn + seed) * count;
    float id = floor(lane);
    float2 h = frac((id+seed)*float2(.79197,.41803) + id*id*float2(.161,.083));
    float2 sway = sin(float2(.47,.31)*_Time.y + h*6.28319 + seed*19.);
    float span = (.021+.034*h.y) * (1.+1.08*weather.x-.77*weather.y+.14*sway.x);
    float width = lerp(.20+.16*h.x,.434,saturate(.78*weather.x+.80*weather.y));
    float x = (frac(lane)-.5 + (h.y-.5)*.068 + .018*sway.y) / width;
    float y = (height + .099*(h.x-.5) + .007*sway.x + .018*weather.y*x) / span;
    float shape = saturate(h.x+.14*sway.y);
    float edge = CloudCut(h.y>.64 ? -x : x,y,shape);
    // A detached wisp draws out under the main shape as the wind strengthens.
    float tail = min(.055+.066*weather.y-abs(y+.55+.11*sway.x),
                     (.22+.32*weather.y-abs(x+.31-.09*sway.y))*1.4);
    float wisp = smoothstep(.43,.78,h.y+.54*weather.y);
    return max(smoothstep(-aa,aa,edge*span),wisp*smoothstep(-aa,aa,tail*span));
}

float CloudLayers(float turn, float y, float3 ray, float seed, float height, float stretch)
{
    float aa = max(.00032,.65*max(length(ddx(ray)),length(ddy(ray))));

    float3 weather = SkyWeather(_Time.y);
    float travel = weather.z;
    float nearCloud = CloudBank(turn-3.*travel,(y-height)*stretch,8.,seed,aa*stretch,weather);
    float farCloud = CloudBank(turn-2.*travel,(y-.207)*1.45,13.,seed+.315,aa*1.45,weather);
    float high = CloudBank(turn-4.*travel,(y-height-.105)*1.07,7.,seed+.179,aa*1.07,weather);
    float back = max((.32+.29*weather.x)*farCloud, (.66*weather.x+.31*weather.y)*high);
    return max((.83+.09*weather.x)*nearCloud,back);
}
#endif
