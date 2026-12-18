extends Node

const Garden = preload("garden.gd")
const Lantern = preload("dusk_lantern.gd")
var current: Node
var night: Node3D
var wick: OmniLight3D
var crt: OmniLight3D
var song: AudioStreamPlayer3D
var clock := 0.0
var check := 0.0
var wood: ShaderMaterial

func _process(delta: float) -> void:
	check -= delta
	if check <= 0.0:
		check = .35
		var world := get_node_or_null("../ZoneHost/Act1ConnectedWorld")
		if world and world != current and world.has_node("InhabitedVillage"):
			current = world
			night = world.get_node_or_null("Act1CoreWorldGreybox/SeasonGardens/SummerNight") as Node3D
			if night:
				_dress(world)
		if is_instance_valid(song):
			var camera := get_viewport().get_camera_3d()
			var near := camera and song.global_position.distance_squared_to(camera.global_position) < 121.
			if near and night.is_visible_in_tree() and song.is_visible_in_tree():
				if not song.playing:
					song.play()
			elif song.playing:
				song.stop()
	if not is_instance_valid(night):
		return
	clock += delta
	var lit := night.is_visible_in_tree()
	if is_instance_valid(wick):
		wick.get_parent().visible = lit
		wick.light_energy = .66 + .034*sin(clock*8.7) + .019*sin(clock*14.1)
	if is_instance_valid(crt):
		crt.visible = lit
		var cut := floorf(clock*.58 + .14*sin(clock*2.7))
		var level := .55 + .26*sin(cut*43.3) + .1*sin(clock*23.) + .04*sin(clock*49.)
		crt.light_energy = level
		crt.light_color = Color("7ea9ff").lerp(Color("d3dcff"), .5+.48*sin(cut*17.))

func _dress(world: Node) -> void:
	wood = ShaderMaterial.new()
	wood.shader = preload("dusk_wood.gdshader")
	wood.set_shader_parameter("planks", preload("dusk_wood.png"))
	var fence := world.get_node_or_null("StreetFrontages/FrontageWood") as MeshInstance3D
	if fence:
		fence.material_override = wood
	var gate := world.get_node_or_null("Act1CoreWorldGreybox/BabaiYardSideGateExploration/BabaiYardLooseSideGate") as Node3D
	if not gate:
		return
	_wicket(gate)
	_flowers(gate)
	var closest: Node3D
	var linen := StandardMaterial3D.new()
	linen.albedo_texture = preload("dusk_living.png")
	linen.cull_mode = BaseMaterial3D.CULL_DISABLED
	linen.roughness = .92
	for window in world.find_children("BabaiActiveWindow*", "Node3D", true, false):
		_curtain(window, linen)
		if not closest or gate.global_position.distance_squared_to(window.global_position) < gate.global_position.distance_squared_to(closest.global_position):
			closest = window
	if closest:
		crt = OmniLight3D.new()
		crt.name = "TubeLight"
		crt.position = Vector3(0, -.12, -.46)
		crt.omni_range = 2.45
		closest.add_child(crt)
		song = AudioStreamPlayer3D.new()
		song.stream = preload("res://assets/audio/act1/sound_mood/song_kubalek.wav")
		song.position = Vector3(0, -.27, -1.35)
		song.bus = "Ambience"
		song.volume_db = -20
		song.unit_size = 1.8
		song.max_distance = 11
		song.attenuation_filter_cutoff_hz = 1550
		song.attenuation_filter_db = -19
		closest.add_child(song)

func _wicket(gate: Node3D) -> void:
	# Leave the hinge and the service opening clear. Batch the fixed pieces.
	var boards := SurfaceTool.new()
	boards.begin(Mesh.PRIMITIVE_TRIANGLES)
	for z in [-.15, 1.51]:
		_board(boards, Vector3(-.14,1.05,z), Vector3(.145,2.1,.145), "32635b")
		_board(boards, Vector3(-.14,2.02,z), Vector3(.22,.085,.20), "d4c69e")
		_board(boards, Vector3(-.14,2.16,z), Vector3(.68,.11,.125), "32635b")
	_board(boards, Vector3(-.14,2.11,.68), Vector3(.14,.14,1.56), "32534a")
	for side in [-1.,1.]:
		for k in range(-2,3):
			_board(boards, Vector3(-.14+.205*side,2.32,.68+k*.398), Vector3(.445,.025,.018), "394845", -.39*side)
		for end in [-.15,1.51]:
			_board(boards, Vector3(-.14+.19*side,2.235,end), Vector3(.423,.069,.081), "2c5048", -.39*side)
		_board(boards, Vector3(-.14+.078*side,2.116,.68), Vector3(.024,.022,1.65), "c1be98")
		_board(boards, Vector3(-.14+.205*side,2.29,.68), Vector3(.45,.046,2.09), "445053", -.39*side)
		_board(boards, Vector3(-.14+.39*side,2.18,.68), Vector3(.04,.081,2.1), "d9caa4")
	_board(boards, Vector3(-.14,2.382,.68), Vector3(.086,.042,2.12), "394845")
	_board(boards, Vector3(.066,1.46,1.51), Vector3(.29,.045,.30), "66513a")
	_board(boards, Vector3(.014,1.357,1.51), Vector3(.24,.041,.065), "66513a", .72)
	var fixed := MeshInstance3D.new()
	fixed.mesh = boards.commit()
	fixed.material_override = wood
	fixed.name = "WicketCanopy"
	gate.add_child(fixed)
	var flame := Node3D.new()
	gate.add_child(flame)
	Lantern.mount(flame, preload("res://assets/generated/summer_lantern.glb"), Vector3(.084,1.484,1.51))
	wick = OmniLight3D.new()
	wick.position = Vector3(.18,1.63,1.51)
	wick.light_color = Color("ffaf61")
	wick.omni_range = 3.65
	flame.add_child(wick)

func _board(st: SurfaceTool, center: Vector3, size: Vector3, paint: String, angle := 0.) -> void:
	var box := BoxMesh.new()
	box.size = size
	var a := box.get_mesh_arrays()
	var basis := Basis(Vector3.BACK, angle)
	st.set_color(Color(paint).srgb_to_linear())
	for i in a[Mesh.ARRAY_INDEX]:
		st.set_normal(basis * a[Mesh.ARRAY_NORMAL][i])
		st.add_vertex(center + basis * a[Mesh.ARRAY_VERTEX][i])

func _flowers(gate: Node3D) -> void:
	var mat := ShaderMaterial.new()
	mat.shader = preload("dusk_garden.gdshader")
	mat.set_shader_parameter("leaf", preload("dusk_living.png"))
	var rng := RandomNumberGenerator.new()
	rng.seed = 726
	for i in 5:
		var patch := MultiMeshInstance3D.new()
		var batch := MultiMesh.new()
		batch.transform_format = MultiMesh.TRANSFORM_3D
		batch.mesh = Garden._clump(rng,i,mat)
		batch.instance_count = 3
		for j in 3:
			var z := -2.37-i*.35 if j == 0 else (1.72+i*.133 if j == 1 else -2.58-i*.35)
			var pos := Vector3(rng.randf_range(.15,.34),0,z)
			batch.set_instance_transform(j, Transform3D(Basis(Vector3.UP,rng.randf()*TAU),pos))
		patch.multimesh = batch
		patch.visibility_range_end = 29
		patch.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		gate.add_child(patch)

func _curtain(window: Node3D, linen: Material) -> void:
	var pane := window.find_child("Babai_Window*_Glass", true, false) as MeshInstance3D
	if not pane or not pane.mesh is QuadMesh:
		return
	var size: Vector2 = pane.mesh.size
	var strip := SurfaceTool.new()
	strip.begin(Mesh.PRIMITIVE_TRIANGLES)
	strip.set_material(linen)
	var drop := .12 + float(String(window.name).hash()%5)*.021
	for i in 48:
		for corner in [0,1,2,2,1,3]:
			var u := (i+float(corner%2))/48.
			var v := float(corner>>1)
			var fold := sin(TAU*8.*u)
			strip.set_uv(Vector2(.508+.484*u,.51+.16*v))
			strip.add_vertex(Vector3((u-.5)*size.x,size.y*.5+.019-v*(drop+.013*fold+.041*sin(PI*u)),.044+.011*fold))
	strip.generate_normals()
	var fabric := MeshInstance3D.new()
	fabric.mesh = strip.commit()
	fabric.name = "LinenValance"
	fabric.visibility_range_end = 24
	fabric.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	pane.add_child(fabric)
