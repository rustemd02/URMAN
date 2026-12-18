float3 source=Texture2DSample(Atlas,AtlasSampler,TexCoord).rgb;
float l=dot(source,float3(.27,.62,.11));
float bark=smoothstep(.008,.054,source.r-source.g);
float grain=Texture2DSample(Atlas,AtlasSampler,TexCoord*13).g;
float3 needles=lerp(float3(.006,.013,.009),float3(.052,.098,.029),smoothstep(.012,.62,l));
return float4(lerp(needles*(.69+.56*grain),source*.53,bark),.85);
