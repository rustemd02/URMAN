extends Node3D

var lake=ShaderMaterial.new()
var wait=0.
var age=8.
var voice=AudioStreamPlayer3D.new()
var turn=0
var tip:Vector3
var w

func _ready():
	w=get_parent()
	tip=Vector3(w.pier_end.x,w.WATER,w.pier_end.y)
	var fog=FogVolume.new()
	fog.size=Vector3(140,12,126)
	fog.position=Vector3(105,w.WATER+2,43)
	fog.material=ShaderMaterial.new()
	fog.material.shader=preload("dusk_mist.gdshader")
	add_child(fog)
	lake.shader=preload("dusk_water.gdshader")
	lake.set_shader_parameter("ripple",load(w.PAINT+"snow_micro_normal.png"))
	for node in w.get_children():
		if node is MeshInstance3D and node.mesh is PlaneMesh:
			node.material_override=lake
	voice.max_distance=38
	voice.unit_size=8
	voice.volume_db=-7
	add_child(voice)

func _process(dt):
	age+=dt
	lake.set_shader_parameter("age",age)
	var dist=tip.distance_to(w.driver.position)
	if dist>29: return
	wait-=dt
	if wait>0: return
	turn+=1
	var side=1. if turn%2 else -1.
	voice.position=tip+Vector3(-1.3,1.,side*.87)
	voice.stream=preload("res://assets/audio/act1/foley/parquet/creak_01.wav")
	voice.pitch_scale=.74
	voice.play()
	wait=17.+4.*sin(turn*7.3)
	await get_tree().create_timer(1.86).timeout
	voice.position=tip+Vector3(-1.5,.1,side*1.54)
	voice.stream=preload("res://assets/audio/act1/bath_spirit/spirit_wet_step.wav")
	voice.pitch_scale=.78
	voice.play()
	age=0.
	lake.set_shader_parameter("source",Vector2(voice.position.x,voice.position.z))
