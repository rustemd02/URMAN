extends RefCounted

# Bake the throat layer once. Keep the consonants and the timing of the
# original take, roughen only the sustained, voiced portion of the vowel.
static func strain(source:AudioStreamWAV) -> AudioStreamWAV:
	if source.format!=AudioStreamWAV.FORMAT_16_BITS or source.stereo:
		return source
	var pcm=source.data
	var out=PackedByteArray()
	out.resize(pcm.size())
	var rate=float(source.mix_rate)
	var low=0.
	var body=0.
	var air=0.
	var rng=RandomNumberGenerator.new()
	rng.seed=341
	for i in range(0,pcm.size(),2):
		var t=float(i)*.5/rate
		var x=pcm.decode_s16(i)/32768.
		var voiced=smoothstep(.15,.23,t)*(1.-smoothstep(.68,.92,t))
		var stress=smoothstep(.32,.54,t)*voiced
		low+=.39*(x-low)
		body+=.086*(x-body)
		air=lerpf(air,rng.randf_range(-1.,1.),.72)
		var pulse=sin(TAU*36.*t+1.6*sin(TAU*5.7*t))
		var rasp=(low-body)*(.62+.27*pulse)+absf(low)*air*.14
		var raw=x+(x-low)*.39+voiced*rasp
		var strained=tanh(raw*(1.72+stress*.87))*.83
		var sample_value=lerpf(x,strained,voiced)
		out.encode_s16(i,roundi(clampf(sample_value,-.9,.9)*32767.))
	var clip=AudioStreamWAV.new()
	clip.format=source.format
	clip.mix_rate=source.mix_rate
	clip.data=out
	return clip
