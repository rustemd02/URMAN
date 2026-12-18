extends Node3D
const UP=Vector3.UP

# No forced camera turn. A glance past the pier arms the one-shot;
# the fall only advances when the far end of the pier is in view.
enum Phase { WAITING, FALL, SUBMERGED, GONE }
var phase=Phase.WAITING
var elapsed=0.
var seen=0.
var lake=ShaderMaterial.new()
var age=8.
var laugh=AudioStreamPlayer3D.new()
var splash=preload("dusk_splash.gd").new()
var entry:Vector3
var w
var shadow=MeshInstance3D.new()
var halo=OmniLight3D.new()

func _ready():
	w=get_parent()
	entry=Vector3(w.pier_end.x-.52,w.WATER,w.pier_end.y+3.06)
	var fog=FogVolume.new()
	fog.size=Vector3(154,12,126)
	fog.position=Vector3(98,w.WATER+2,43)
	fog.material=ShaderMaterial.new()
	fog.material.shader=preload("dusk_mist.gdshader")
	add_child(fog)
	lake.shader=preload("dusk_water.gdshader")
	lake.set_shader_parameter("ripple",load(w.PAINT+"snow_micro_normal.png"))
	for node in w.get_children():
		if node is MeshInstance3D and node.mesh is PlaneMesh:
			node.material_override=lake
	# ZyryTSounds, witch (laughing).wav, CC0
	# https://freesound.org/people/ZyryTSounds/sounds/237984/
	var path="res://scenes/valley/dusk_lake_voice.mp3"
	laugh.stream=load(path) if ResourceLoader.exists(path) else AudioStreamMP3.load_from_file(path)
	laugh.unit_size=3.4
	laugh.max_distance=28.
	laugh.pitch_scale=.88
	laugh.volume_db=-12.
	laugh.max_db=-10.
	add_child(laugh)
	add_child(splash)
	_silhouette()
	add_child(preload("dusk_pursuit.gd").new())

func _silhouette():
	# A bent, soft-edged volume rather than an identifiable person. No
	# head, limbs, takeoff animation, or idle pose above the water.
	var shape=SphereMesh.new()
	shape.radial_segments=24
	shape.rings=14
	shape.radius=.47
	shape.height=1.56
	shadow.mesh=shape
	var shader=Shader.new()
	shader.code="""
shader_type spatial;
render_mode unshaded,depth_draw_never;
void vertex(){
	float h=VERTEX.y;
	VERTEX.z+=.24*h*h+.046*sin(8.*h);
	VERTEX.x*=.81-.18*h;
	VERTEX.z*=.86-.31*h+.13*cos(13.*h);
}
void fragment(){
	float edge=smoothstep(.0,.54,dot(NORMAL,VIEW));
	ALBEDO=vec3(.003,.007,.011);
	ALPHA=.92*edge;
}
"""
	var ink=ShaderMaterial.new()
	ink.shader=shader
	shadow.material_override=ink
	shadow.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	shadow.hide()
	add_child(shadow)
	# Faint backscatter behind the falling shape, present before it moves.
	halo.position=entry+Vector3(1.95,.87,.15)
	halo.omni_range=5.1
	halo.light_color=Color("8da5ac")
	halo.light_energy=.72
	halo.light_volumetric_fog_energy=1.45
	add_child(halo)

func _watching() -> bool:
	var target=entry+UP*.68
	if w.camera.is_position_behind(target): return false
	var rect=w.camera.get_viewport().get_visible_rect()
	var screen:Vector2=w.camera.unproject_position(target)
	var margin=rect.size*.10
	return Rect2(rect.position+margin,rect.size-2.*margin).has_point(screen)

func _process(dt):
	age+=dt
	lake.set_shader_parameter("age",age)
	var eye:Vector3=w.camera.global_position
	match phase:
		Phase.WAITING:
			if eye.x<31. or absf(eye.z-entry.z)>13. or not _watching():
				seen=0.
				return
			seen+=minf(dt,.06)
			if seen>=.46:
				phase=Phase.FALL
				elapsed=0.
		Phase.FALL:
			if not _watching():
				shadow.hide()
				return
			elapsed+=minf(dt,.05)
			var u=clampf(elapsed/.68,0.,1.)
			shadow.position=entry+Vector3(-.25*(1.-u),1.27-.44*u-1.89*u*u,-.81*(1.-u))
			shadow.rotation.x=.29+.88*u
			shadow.transparency=1.-smoothstep(.0,.23,u)
			shadow.show()
			if elapsed>=.54:
				splash.impact(entry)
				age=0.
				lake.set_shader_parameter("source",Vector2(entry.x,entry.z))
				lake.set_shader_parameter("age",age)
				phase=Phase.SUBMERGED
				elapsed=0.
		Phase.SUBMERGED:
			elapsed+=dt
			shadow.position.y-=dt*5.7
			if elapsed>.13: shadow.hide()
			halo.light_energy=.72*(1.-smoothstep(.0,1.08,elapsed))
			if elapsed>2.42:
				laugh.position=eye+w.camera.basis.z*2.6-w.camera.basis.x*1.35
				laugh.play()
				phase=Phase.GONE
				elapsed=0.
		Phase.GONE:
			elapsed+=dt
			if elapsed>3.: laugh.volume_db=move_toward(laugh.volume_db,-60.,dt*19.)
