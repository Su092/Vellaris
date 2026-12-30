#ifndef ARENA_PROP_MOTION_INCLUDED
#define ARENA_PROP_MOTION_INCLUDED

float4 _ArenaMotion;

float2 ArenaRotate(float2 delta, float angle)
{
    float s, c;
    sincos(angle, s, c);
    return float2(c * delta.x - s * delta.y, s * delta.x + c * delta.y);
}

// UV2 holds rest position in model heights and (model + 1) * 64 + island.
// UV3 holds the original height and the response calibrated over one loop.
// Static props have no encoded island. Keep the original palette UVs intact.
float3 ArenaPropOffset(float4 data, float2 response)
{
    if (_ArenaMotion.y < .5 || data.w < 64.0 || response.x <= 0.0) return 0;
    float model = floor(data.w / 64.0);
    int n = (int)model - 1;
    float k = data.w - model * 64.0;
    int j = (int)k;
    float3 p = data.xyz;
    float h = p.y, gain = response.y;
    float u = _ArenaMotion.x + dot(unity_ObjectToWorld._m03_m23, float2(.143,.213));
    float phase = n * 1.273;
    float breeze = .76*sin(u*2.+phase-.72*h)+.24*sin(u*3.-1.18*h+.38*phase);
    float slow = .82*sin(u+phase-.42*h)+.18*sin(u*3.-.83*h);
    float tip = h*h;

#if defined(ARENA_CLASSIC)
    // Map01 trees, then Map02 lamp, suspended orb and star.
    if (n >= 31)
    {
        float wind = sin(2.*u + phase - .72*h + .19*sin(u + .42*phase));
        return float3(-.97436,0,.225) * (.04 * wind * smoothstep(.09,1.,h) * response.x);
    }
    if(n==3 && j!=0){
      float2 peg=float2(.045,.93);p.xy=peg+ArenaRotate(p.xy-peg, gain*.077*(.8*sin(2.*u+.14)+.2*sin(3.*u)));
    }
    if(n==4 && j==2)p.y+=.060*sin(u+.39);
    if(n==5 && j==1){
      float2 center=float2(.015,.545);p.xy=center+ArenaRotate(p.xy-center, .17*gain*sin(u+.5));p.y+=gain*.043*sin(2.*u-.3);
    }
    // Map03 shell, jelly and the six tree tendrils.
    if(n==6 && j==0){
      float2 hinge=float2(.21,-.35);p.yz=hinge+ArenaRotate(p.yz-hinge, gain*.05*sin(u+.2));
    }
    if(n==7){
      float w=clamp((.55-h)/.55,0.,1.);
      p.y+=.052*sin(2.*u-.39)+.005*sin(3.*u);
      p.x+=.011*sin(u+.26)+.019*w*w*sin(2.*u-w*1.35+.8*p.z);
      p.z+=.012*w*w*cos(2.*u-w);
      p.xz*=1.+.020*sin(2.*u+.34)*smoothstep(.42,.64,h);
    }
    if(n==8 && j>=2){
      // Group the six beads with their own tendrils. A shared transform
      // below the taper keeps each terminal bead round and connected.
      int strand=j<8?j-2:(j==8?2:j==9?0:j==10?3:j==11?4:j==12?5:1);
      float3 a,b;
      if(strand==0){a=float3(.168,.758,.150);b=float3(.296,.387,.264);}
      else if(strand==1){a=float3(-.170,.827,.142);b=float3(-.311,.518,.257);}
      else if(strand==2){a=float3(.158,.761,-.165);b=float3(.255,.354,-.277);}
      else if(strand==3){a=float3(-.219,.837,-.004);b=float3(-.493,.428,.001);}
      else if(strand==4){a=float3(-.137,.820,-.175);b=float3(-.220,.512,-.279);}
      else {a=float3(.224,.746,.004);b=float3(.499,.452,-.001);}
      float w=clamp((a.y-h)/(a.y-b.y-.04),0.,1.);
      float ph=2.*u+.53*(float)strand-.79*w;
      float theta=(.06/length(a.xy-b.xy))*gain*smoothstep(.03,.72,w)*sin(ph);
      p.xy=a.xy+ArenaRotate(p.xy-a.xy, theta);
      p.z+=.009*w*w*cos(ph);
    }
    // Map04 fern and sprouts.
    if(n==9){p.x+=.018*tip*breeze;p.y-=.006*tip*breeze;}
    if(n==10||n==11){
      p.x+=.014*smoothstep(.27,1.,h)*breeze;
      p.y+=.024*abs(p.x)*smoothstep(.46,.84,h)*sin(2.*u-1.2*h+phase+p.x);
    }
#elif defined(ARENA_MAPLE)
    if(n>=12 && n<=14){
      float w=smoothstep(n==12?.12:.32,1.,h);
      p.x+=w*(n==12?.014:.009)*breeze;
      p.y+=w*(.009*p.x*sin(2.*u-p.x+phase));
      p.z+=.004*w*slow;
    }
#elif defined(ARENA_FRONTIER)
    if(n==15||n==17){p.x+=.016*tip*breeze;p.y-=.004*tip*breeze*p.x;p.z+=.006*tip*slow;}
    if(n==16){p.x+=.009*tip*slow;p.y+=abs(p.x)*.011*h*breeze;}
    if(n==19||n==20){p.x+=(n==19?.011:.007)*tip*breeze;p.z+=.003*tip*slow;}
#elif defined(ARENA_GROVE)
    if(n==21&&j!=3){p.x+=.013*tip*sin(2.*u-.37*k);p.z+=.006*tip*slow;}
    if(n==22){p.x+=.008*tip*slow;p.y+=.012*length(p.xz)*smoothstep(.4,.78,h)*breeze;}
    if(n==23&&j!=5){p.x+=.014*tip*sin(2.*u-.65*k-.3*h);p.z+=.005*tip*slow;}

#endif
    // Rigid rotations apply gain to the angle, preserving lengths.
    if (n == 7 || n >= 9) p = data.xyz + gain * (p - data.xyz);
    return (p - data.xyz) * float3(-1,1,1) * response.x;
}
#endif
