float3 v=normalize(Pos-Origin);
float n=Texture2DSample(Atlas,AtlasSampler,frac(v.xy*.83+Clock*.0006)*.49+float2(.006,.505)).r;
float3 sky=lerp(float3(.138,.101,.136),float3(.009,.017,.041),smoothstep(.0,.49,v.z+n*.22));
return float4(sky*(.53+n),1);
