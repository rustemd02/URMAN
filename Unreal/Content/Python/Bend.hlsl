float2 p = Pos.xy*.01;
float2 uv = frac(p*.37)*.493+.003;
float3 clay = Texture2DSample(Atlas,AtlasSampler,uv).rgb;
float3 grass = Texture2DSample(Atlas,AtlasSampler,uv+float2(.5,0)).rgb;
float3 litter = Texture2DSample(Atlas,AtlasSampler,uv+float2(0,.5)).rgb;
// Same centreline as ADuskWorld::LaneX, in metres.
float lateral=p.x-1.42*sin(.213*p.y)-.24*sin(.42*p.y);
float crossPath=length(float2(min(p.x,0),p.y));
bool toLake=crossPath<abs(lateral);
float along=toLake?p.x:p.y;
float across=toLake?p.y:lateral;
float d=min(abs(lateral),crossPath);
float grit=dot(litter,float3(.21,.6,.19))+.62*clay.r;
float noise=grit+.08*sin(4*along+sin(p.y*8))+.09*sin(p.x*11-p.y*4);
float verge=smoothstep(.43,1.08,d+noise*.62+.13*sin(along*1.53+sin(along*.56)));
float track=smoothstep(.04,.44,abs(d-.34));
float2 q=float2(across,along);
float relief=.17*sin(dot(q,float2(3.2,1.57)))+.13*sin(3.8*along+across*6.4)
             +.09*sin(8.7*along-2.8*across)+.06*sin(14*across+along*6);
float edge=abs(across-.34*sin(.83*along)-.11*sin(along*2.7))+.67*noise+relief;
float pool=(1-smoothstep(.13,.25,edge))*(1-verge);
#ifdef DUSK_SKY_RETURN
float3 ray=reflect(-normalize(ViewDir),float3(0,0,1));
float fresnel=.026+.974*pow(1-saturate(ray.z),5);
float skyMask=1-smoothstep(.12,.52,abs(ray.x)+noise*.083);
float3 sky=lerp(float3(.028,.038,.06),float3(.118,.15,.235),skyMask);
return sky*pool*fresnel*.39;
#else
float3 mud = lerp(clay,litter,saturate(.31*noise+.38*track));
float3 surface = lerp(mud,grass*.7,verge);
return float4(surface*(.49-.38*pool),lerp(.42+verge*.42,.072,pool));
#endif
