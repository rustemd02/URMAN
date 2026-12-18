float2 uv = float2(frac(TexCoord.x*3),TexCoord.y);
float3 leaf = Texture2DSample(Atlas,AtlasSampler,uv*.48+.01).rgb;
float3 bark = Texture2DSample(Atlas,AtlasSampler,uv*.48+float2(.51,.01)).rgb;
float light = .64+.36*sin(Origin.y*.027+Origin.x*.031);
float3 foliage = leaf.g*float3(.29,.49,.108)*light;
float3 petal = lerp(float3(.51,.085,.133),float3(.84,.59,.56),light)*(.49+.65*leaf.g);
return float4(TexCoord.x<.33333 ? foliage : (TexCoord.x<.66667 ? bark*.44 : petal),.74);
