float3 q = Pos-Origin;
float2 uv = float2(q.x+q.y+Origin.y*.53,-Pos.z)*.0065;
float3 bare = Texture2DSample(Atlas,AtlasSampler,frac(uv)*.492+.004).rgb;
float3 painted = Texture2DSample(Atlas,AtlasSampler,frac(uv)*.492+float2(.504,.004)).rgb;
float3 c = lerp(bare*.48,painted*Tint.rgb*3.1,smoothstep(.055,.19,bare.r));
return float4(c*lerp(.24,.91,smoothstep(0,49,Pos.z)),.36+bare.r*.48);
