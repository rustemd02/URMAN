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

# Whisper follows the recorded syllables. Three envelope followers drive
# unvoiced breath while the original high frequencies carry the consonants.
static func whisper(source:AudioStreamWAV) -> AudioStreamWAV:
	if source.format!=AudioStreamWAV.FORMAT_16_BITS or source.stereo:
		return source
	var pcm=source.data
	var out=PackedByteArray()
	out.resize(pcm.size())
	var rng=RandomNumberGenerator.new()
	rng.seed=731
	var bass=0.
	var mid=0.
	var high=0.
	var breath=0.
	var throat=0.
	var hiss=0.
	var env=Vector3.ZERO
	for i in range(0,pcm.size(),2):
		var x=pcm.decode_s16(i)/32768.
		var t=float(i)*.5/source.mix_rate
		bass+=.105*(x-bass)
		mid+=.36*(x-mid)
		high+=.72*(x-high)
		var bands=Vector3(mid-bass,high-mid,x-high).abs()
		env=env.lerp(bands,.019)
		var air=rng.randf_range(-1.,1.)
		throat+=.105*(air-throat)
		breath+=.36*(air-breath)
		hiss+=.72*(air-hiss)
		var wind=Vector3(breath-throat,hiss-breath,air-hiss)
		var dry=(x-high)*1.69+(high-mid)*.81+(mid-bass)*.32+x*.085
		var whisper_noise=wind.dot(env)*4.65
		var inhale=smoothstep(.02,.13,t)*(1.-smoothstep(.13,.22,t))
		var tail=smoothstep(.52,.74,t)*(1.-smoothstep(.75,1.12,t))
		var sample_value=tanh((dry+whisper_noise)*1.6+(hiss-throat)*(.067*inhale+.045*tail))
		out.encode_s16(i,roundi(sample_value*27300.))
	var clip=AudioStreamWAV.new()
	clip.format=source.format
	clip.mix_rate=source.mix_rate
	clip.data=out
	return clip
