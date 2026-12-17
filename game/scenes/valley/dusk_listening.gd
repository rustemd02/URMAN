extends Node
## Stereo headphones. Preserve the engine's object panner and room sends.
## Delay the far ear by the extra path around a spherical head (Woodworth).
const RADIUS_MS=1000.*.0875/343.
var listener:Camera3D
var voices=[]
var stereo=false

func _ready():
	var village=get_parent()
	listener=village.camera
	stereo=AudioServer.get_speaker_mode()==AudioServer.SPEAKER_MODE_STEREO
	for source in village.find_children("*","AudioStreamPlayer3D",true,false):
		var send=source.bus
		var idx=AudioServer.bus_count
		var label="DuskEar_%s"%source.get_instance_id()
		AudioServer.add_bus()
		AudioServer.set_bus_name(idx,label)
		AudioServer.set_bus_send(idx,send)
		var delay=AudioEffectDelay.new()
		if stereo:
			delay.dry=0.
			delay.set("tap1_active",true)
			delay.set("tap2_active",true)
			delay.set("tap1_pan",-1.)
			delay.set("tap2_pan",1.)
			delay.set("tap1_level_db",0.)
			delay.set("tap2_level_db",0.)
			delay.set("tap1_delay_ms",4.)
			delay.set("tap2_delay_ms",4.)
			delay.set("feedback_active",false)
			AudioServer.add_bus_effect(idx,delay)
			source.panning_strength=.72
		var shade=AudioEffectLowPassFilter.new()
		shade.cutoff_hz=17500.
		shade.resonance=.25
		AudioServer.add_bus_effect(idx,shade)
		source.bus=label
		voices.append({"source":source,"label":label,"send":send,"delay":delay,"filter":shade,"lag":0.})

func _physics_process(dt):
	var blend=1.-exp(-dt*17.)
	for v in voices:
		var src:AudioStreamPlayer3D=v.source
		var ray=src.global_position-listener.global_position
		var distance=ray.length()
		if distance>src.max_distance+2: continue
		var direction=listener.global_basis.inverse()*ray.normalized()
		if stereo:
			var side=clampf(direction.x,-1.,1.)
			var lag=RADIUS_MS*(asin(side)+side)
			v.lag=lerpf(v.lag,lag,blend)
			v.delay.set("tap1_delay_ms",4.+maxf(v.lag,0.))
			v.delay.set("tap2_delay_ms",4.+maxf(-v.lag,0.))
		var rear=smoothstep(-.18,.95,direction.z)
		var cutoff=lerpf(17500.,7300.,rear)/(1.+distance*.016)
		v.filter.cutoff_hz=lerpf(v.filter.cutoff_hz,cutoff,blend)

func _exit_tree():
	for v in voices:
		if is_instance_valid(v.source): v.source.bus=v.send
		var idx=AudioServer.get_bus_index(v.label)
		if idx>0: AudioServer.remove_bus(idx)
