float3 base=Texture2DSample(Atlas,AtlasSampler,TexCoord).rgb;
float height=Pos.z*.01;
float logMask=smoothstep(.22,.37,height)*(1.-smoothstep(2.68,2.98,height));
float trim=smoothstep(.23,.54,dot(base,float3(.3,.6,.1)));
float3 washed=lerp(base,base*Tint.rgb,logMask*(1-trim));
float damp=1-.29*(1-smoothstep(.2,.82,height));
return float4(washed*damp,lerp(.58,.8,logMask));
