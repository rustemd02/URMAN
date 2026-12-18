float2 p = Pos.xy*.01;
float2 uv = frac(p*.37)*.493+.003;
float3 clay = Texture2DSample(Atlas,AtlasSampler,uv).rgb;
float3 grass = Texture2DSample(Atlas,AtlasSampler,uv+float2(.5,0)).rgb;
float3 litter = Texture2DSample(Atlas,AtlasSampler,uv+float2(0,.5)).rgb;
float along = p.x>1 ? p.x : p.y;
float d = min(abs(p.x),length(float2(min(p.x,0),p.y)));
float noise = (litter.r+clay.r)*1.6+.12*sin(5*along+sin(p.y*8))+.09*sin(p.x*11-p.y*4);
float verge = smoothstep(.47,1.21,d+noise*.49);
float track = smoothstep(.04,.43,abs(d-.38));
float across = p.x>1 ? p.y : p.x;
float trough = abs(across-.22*sin(1.33*along)-.16*sin(.62*along+.8));
float relief = .08*sin(along*6.9+across*17)+.13*sin(3.1*along+across*2);
float edge = trough+relief+.22*noise+.15*sin(along*1.83);
float pool = (1-smoothstep(.22,.31,edge))*(1-verge);
#ifdef DUSK_SKY_RETURN
float3 ray=reflect(-normalize(ViewDir),float3(0,0,1));
float fresnel=.026+.974*pow(1-saturate(ray.z),5);
float skyMask=1-smoothstep(.12,.52,abs(ray.x)+noise*.083);
float3 sky=lerp(float3(.028,.038,.06),float3(.118,.15,.235),skyMask);
return sky*pool*fresnel*.63;
#else
float3 mud = lerp(clay,litter,saturate(.31*noise+.38*track));
float3 surface = lerp(mud,grass*.7,verge);
return float4(surface*(.49-.38*pool),lerp(.42+verge*.42,.072,pool));
#endif
