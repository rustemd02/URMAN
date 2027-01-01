extends Node

const JOINERY = preload("winter_joinery.png")
const WINTER_ATLAS = preload("winter_surface.png")
const Garden = preload("garden.gd")
const Lantern = preload("dusk_lantern.gd")
var compact_render := OS.get_environment("URMAN_COMPACT_RENDER") == "1"
var current: Node
var night: Node3D
var winter := false
var wick: OmniLight3D
var crt: OmniLight3D
var song: AudioStreamPlayer3D
var window_song_played := false
var clock := 0.0
var check := 0.0
var wood: ShaderMaterial
var glow: ShaderMaterial
var hinge: Node3D
var passage := 0.0
var trunks: Array[MeshInstance3D] = []
var bark_materials: Array[ShaderMaterial] = []

func _ready() -> void:
	if OS.get_environment("URMAN_QUIET_START") == "1" and not get_window().has_meta("quiet_started"):
		get_window().set_meta("quiet_started",true)
		get_window().mode = Window.MODE_MINIMIZED
		print("Quiet start: ",AudioServer.get_driver_name()," mode ",get_window().mode)

func _process(delta: float) -> void:
	check -= delta
	if check <= 0.0:
		check = .35
		var world := get_node_or_null("../ZoneHost/Act1ConnectedWorld")
		if world and world != current and world.process_mode != Node.PROCESS_MODE_DISABLED and world.has_node("InhabitedVillage"):
			trunks.clear()
			bark_materials.clear()
			current = world
			var club := world.get_node_or_null("Act1CoreWorldGreybox/SovkhozSquare/HouseOfCulture")
			if club and not club.has_node("ConcertNight"):
				var dress := preload("club.gd").new()
				dress.name = "ConcertNight"
				club.add_child(dress)
			night = world.get_node_or_null("Act1CoreWorldGreybox/SeasonGardens/SummerNight") as Node3D
			winter = not world.has_node("Act1CoreWorldGreybox/SeasonGardens")
			if winter:
				night = world.get_node_or_null("WinterHouseLights") as Node3D
			if night:
				_dress(world)
		# A photo transition can detach a still-live world or individual
		# render batches. Only nodes in the current tree have world poses.
		if not trunks.is_empty() and world and world == current and world.is_inside_tree():
			var view := get_viewport().get_camera_3d()
			if view and view.is_inside_tree():
				var eye := view.global_position
				for i in trunks.size():
					var tree := trunks[i]
					if not is_instance_valid(tree) or not tree.is_inside_tree():
						continue
					var near_tree := tree.global_position.distance_squared_to(eye) < 625.
					if near_tree and not tree.material_overlay:
						tree.material_overlay = bark_materials[i]
					elif not near_tree and tree.material_overlay == bark_materials[i]:
						tree.material_overlay = null
		if not window_song_played and is_instance_valid(song) and _window_song_audible():
			window_song_played = true
			song.volume_db = -60.0
			song.play()
	if is_instance_valid(song) and song.playing:
		var audible := _window_song_audible()
		song.volume_db = move_toward(song.volume_db, -20.0 if audible else -60.0, delta * (90.0 if audible else 190.0))
		if not audible and song.volume_db <= -60.0:
			song.stop()
	if compact_render:
		_budget()
	if not is_instance_valid(night) or not night.is_inside_tree():
		return
	clock += delta
	var lit := night.is_visible_in_tree()
	if not winter and is_instance_valid(hinge) and is_instance_valid(glow):
		var target := 1.0 if hinge.rotation.y > .84 else 0.0
		if passage != target:
			passage = move_toward(passage,target,delta*.22)
			glow.set_shader_parameter("passage",passage)
	if is_instance_valid(wick):
		wick.get_parent().visible = lit
		wick.light_energy = .66 + .034*sin(clock*8.7) + .019*sin(clock*14.1)
	if is_instance_valid(crt):
		crt.visible = lit
		var cut := floorf(clock*.58 + .14*sin(clock*2.7))
		var level := .55 + .26*sin(cut*43.3) + .1*sin(clock*23.) + .04*sin(clock*49.)
		crt.light_energy = level
		crt.light_color = Color("7ea9ff").lerp(Color("d3dcff"), .5+.48*sin(cut*17.))

func _window_song_audible() -> bool:
	if get_tree().paused or not song.is_inside_tree() or not song.is_visible_in_tree():
		return false
	if not is_instance_valid(night) or not night.is_visible_in_tree():
		return false
	# The windows stay visible from the family table, even in the house zone.
	if not is_instance_valid(current) or not current.get_meta("activeExteriorAtmosphere", false):
		return false
	if current.get_meta("physicalInterior", "") != "":
		return false
	var camera := get_viewport().get_camera_3d()
	if not camera or not camera.is_inside_tree():
		return false
	if song.global_position.distance_squared_to(camera.global_position) >= song.max_distance * song.max_distance:
		return false
	var player := get_tree().get_first_node_in_group("player_controller")
	return (player != null and player.is_ancestor_of(camera) and not player.get("ModalOpen")
		and not player.get("VehicleControlled") and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED)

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
	hinge = gate.get_node("LooseBoardHinge")
	if winter:
		_dim_frontage(gate)
		_frost_house(world)
		var rowan := world.get_node_or_null("Act1CoreWorldGreybox/BabaiWinterRowan") as MeshInstance3D
		if rowan:
			var bark := ShaderMaterial.new()
			bark.shader = preload("winter_rowan.gdshader")
			bark.set_shader_parameter("living",JOINERY)
			rowan.material_override = bark
		_snowbanks(world)
		if not compact_render:
			_orchard(world)
		var timber := ShaderMaterial.new()
		timber.shader = preload("winter_timber.gdshader")
		timber.set_shader_parameter("boards",WINTER_ATLAS)
		for slats in gate.get_parent().find_children("*Pickets","MeshInstance3D",true,false):
			slats.material_override = timber
		wood = timber.duplicate()
		wood.set_shader_parameter("painted",true)
	_wicket(gate)
	_lane(gate)
	if not winter:
		_yard_path(gate)
		_flowers(gate)
	var closest: Node3D
	var linen := StandardMaterial3D.new()
	linen.albedo_texture = preload("dusk_living.png")

	linen.cull_mode = BaseMaterial3D.CULL_DISABLED
	linen.roughness = .92
	var lace := ShaderMaterial.new()
	lace.shader = preload("winter_lace.gdshader")
	lace.set_shader_parameter("fabric",JOINERY)
	for window in world.find_children("BabaiActiveWindow*", "Node3D", true, false):
		_curtain(window, lace if winter else linen)
		if not closest or gate.global_position.distance_squared_to(window.global_position) < gate.global_position.distance_squared_to(closest.global_position):
			closest = window
	if closest:
		crt = OmniLight3D.new()
		crt.name = "TubeLight"
		crt.position = Vector3(0, -.12, -.46)
		crt.omni_range = 2.45
		closest.add_child(crt)
		window_song_played = false
		song = AudioStreamPlayer3D.new()
		song.stream = preload("res://assets/audio/act1/sound_mood/song_kubalek.wav")
		song.position = Vector3(0, -.27, -1.35)
		song.bus = "Ambience"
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
	if winter:
		for side in [-1.,1.]:
			_snow_cap(fixed,Vector3(-.14+.205*side,2.351,.68),Vector3(.456,.062,2.115),-.39*side)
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
			var pos := Vector3(rng.randf_range(.15,.34) if j==1 else -.21,0,z)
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
			strip.set_uv(Vector2(u,v) if winter else Vector2(.508+.484*u,.51+.16*v))
			strip.add_vertex(Vector3((u-.5)*size.x,size.y*.5+.019-v*(drop+.013*fold+.041*sin(PI*u)),.044+.011*fold))
	strip.generate_normals()
	var fabric := MeshInstance3D.new()
	fabric.mesh = strip.commit()
	fabric.name = "LinenValance"
	fabric.visibility_range_end = 24
	fabric.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	pane.add_child(fabric)

func _yard_path(gate: Node3D) -> void:
	var swarm := MultiMeshInstance3D.new()
	swarm.name = "PorchFireflies"
	var batch := MultiMesh.new()
	batch.transform_format = MultiMesh.TRANSFORM_3D
	var quad := QuadMesh.new()
	quad.size = Vector2(.137,.137)
	glow = ShaderMaterial.new()
	glow.shader = preload("fireflies.gdshader")
	quad.material = glow
	batch.mesh = quad
	batch.instance_count = 17
	for i in batch.instance_count:
		batch.set_instance_transform(i, Transform3D.IDENTITY)
	batch.custom_aabb = AABB(Vector3(-3.4,0,-.8),Vector3(4.6,2.,5.6))
	swarm.multimesh = batch
	swarm.visibility_range_end = 17
	swarm.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	gate.add_child(swarm)
	swarm.visible = night.visible
	night.visibility_changed.connect(func(): swarm.visible = night.visible)
	passage = 1. if hinge.rotation.y > 1. else 0.
	glow.set_shader_parameter("passage",passage)

func _ground(gate: Node3D, p: Vector3) -> Vector3:
	var at := gate.to_global(p)
	var probe := PhysicsRayQueryParameters3D.create(at+Vector3.UP*.21, at-Vector3.UP*.55, 1)
	var hit := gate.get_world_3d().direct_space_state.intersect_ray(probe)
	if not hit.is_empty() and hit.normal.y > .84:
		return gate.to_local(hit.position)
	return p

func _lane(gate: Node3D) -> void:
	await get_tree().physics_frame
	if not is_instance_valid(gate):
		return
	var curve := Curve3D.new()
	for point in [Vector3(1.34,0,3.78),Vector3(1.13,0,2.4),Vector3(.66,0,1.08),Vector3(0,0,.68),Vector3(-.75,0,.8),Vector3(-1.22,0,1.54),Vector3(-1.26,0,2.8),Vector3(-1.65,0,3.67),Vector3(-2.44,0,4.14)]:
		curve.add_point(point)
	var length := curve.get_baked_length()
	var trail := SurfaceTool.new()
	trail.begin(Mesh.PRIMITIVE_TRIANGLES)
	var mat := ShaderMaterial.new()
	mat.shader = preload("path.gdshader")
	mat.set_shader_parameter("winter",winter)
	mat.set_shader_parameter("packed_ice",preload("snow_fields.png"))
	mat.set_shader_parameter("earth",WINTER_ATLAS if winter else preload("dusk_earth.png"))
	trail.set_material(mat)
	for i in 45:
		var t := float(i)/44.
		var at := curve.sample_baked(t*length,true)
		var lateral := Vector3.UP.cross(curve.sample_baked(minf(length,t*length+.18),true)-curve.sample_baked(maxf(0,t*length-.18),true)).normalized()
		for j in 3:
			var p := at+lateral*(j-1)*(.46+.046*sin(i*1.35+j))
			trail.set_normal(Vector3.UP)
			trail.set_uv(Vector2(.5*j,t*3.8))
			trail.add_vertex(_ground(gate,p)+Vector3.UP*.017)
		if i>0:
			for j in 2:
				for k in [0,1,3,3,1,4]:
					trail.add_index((i-1)*3+j+k)
	var path := MeshInstance3D.new()
	path.name = "WornGardenPath"
	path.mesh = trail.commit()
	path.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	path.visibility_range_end = 24
	gate.add_child(path)
	var seat := _ground(gate,Vector3(.40,0,-3.22))
	var body := StaticBody3D.new()
	body.name = "LaneBench"
	body.position = seat
	body.rotation.y = PI*.5
	gate.add_child(body)
	var bench := preload("res://assets/generated/village_bench.glb").instantiate()
	bench.scale.x = .86
	body.add_child(bench)
	if winter:
		_snow_cap(body,Vector3(0,.481,.05),Vector3(1.64,.047,.49),0.)
	for back in [false,true]:
		var contact := CollisionShape3D.new()
		var box := BoxShape3D.new()
		box.size = Vector3(1.63,.43,.09 if back else .48)
		contact.position = Vector3(0,.66 if back else .235,-.215 if back else .05)
		contact.shape = box
		body.add_child(contact)

var limited_camera: Camera3D
var previous_far := 0.
var previous_scale := 1.
var previous_lod := 1.
var previous_aa := Viewport.MSAA_DISABLED

func _budget() -> void:
	var viewport := get_viewport()
	var camera := viewport.get_camera_3d()
	var active := is_instance_valid(hinge) and hinge.is_visible_in_tree() and camera and camera.global_position.distance_squared_to(hinge.global_position)<324.
	if previous_far > 0. and (not active or limited_camera != camera):
		if is_instance_valid(limited_camera):
			limited_camera.far = previous_far
		previous_far = 0.
		viewport.scaling_3d_scale = previous_scale
		viewport.mesh_lod_threshold = previous_lod
		viewport.msaa_3d = previous_aa
		limited_camera = null
	if not active:
		return
	if not is_instance_valid(limited_camera):
		limited_camera = camera
		previous_far = camera.far
		previous_scale = viewport.scaling_3d_scale
		previous_lod = viewport.mesh_lod_threshold
		previous_aa = viewport.msaa_3d
	var pixels := Vector2(get_window().size)
	camera.far = minf(previous_far,37.)
	var scale := clampf(sqrt(1500000./maxf(1.,pixels.x*pixels.y)),.5,1.)
	if not is_equal_approx(viewport.scaling_3d_scale,scale):
		viewport.scaling_3d_scale = scale
	viewport.msaa_3d = Viewport.MSAA_DISABLED
	viewport.mesh_lod_threshold = maxf(2.65,previous_lod)

func _snow_cap(parent: Node3D, at: Vector3, size: Vector3, pitch: float) -> void:
	var snow := MeshInstance3D.new()
	var slab := PlaneMesh.new()
	slab.size = Vector2(size.x,size.z)
	slab.subdivide_width = ceili(size.x*32)
	slab.subdivide_depth = ceili(size.z*32)
	var surface := ShaderMaterial.new()
	surface.shader = preload("winter_cap.gdshader")
	surface.set_shader_parameter("snow",WINTER_ATLAS)
	surface.set_shader_parameter("crystals",preload("res://assets/textures/painterly/snow_micro_normal.png"))
	slab.material = surface
	snow.mesh = slab
	snow.position = at + Vector3.UP*.009
	snow.rotation.z = pitch
	snow.visibility_range_end = 31
	parent.add_child(snow)

func _dim_frontage(gate: Node3D) -> void:
	# Leave the porch lantern and neighbouring parcels in their existing cells.
	for row in night.get_children():
		if not row is MultiMeshInstance3D:
			continue
		var batch: MultiMesh = row.multimesh
		var count := 0
		for i in batch.instance_count:
			var pose := batch.get_instance_transform(i)
			var local := gate.to_local(row.to_global(pose.origin))
			if local.x < -2.95 and local.x > -6. and absf(local.z-4.29)<10.3 and local.y>2.32:
				continue
			if i != count:
				batch.set_instance_transform(count,pose)
				batch.set_instance_color(count,batch.get_instance_color(i))
			count += 1
		batch.visible_instance_count = count

func _frost_house(world: Node) -> void:
	var shell := world.find_child("BabaiWide_Dwelling",true,false)
	if not shell:
		return
	for wall in ["Front","Back","West","East"]:
		var logs := shell.get_node_or_null("Babai_Wall_"+wall) as MeshInstance3D
		if not logs:
			continue
		var stain := ShaderMaterial.new()
		stain.shader = preload("winter_logs.gdshader")
		var side: bool = wall in ["West","East"]
		var center := logs.get_aabb().get_center()
		stain.set_shader_parameter("side_wall",side)
		stain.set_shader_parameter("axis",center.x if side else center.z)
		stain.set_shader_parameter("atlas",WINTER_ATLAS)
		logs.material_override = stain
	var glass := ShaderMaterial.new()
	glass.shader = preload("winter_glass.gdshader")
	glass.set_shader_parameter("frost",JOINERY)
	var paint := ShaderMaterial.new()
	paint.shader = preload("winter_paint.gdshader")
	paint.set_shader_parameter("grain",JOINERY)
	for frame in shell.find_children("Babai_Window*_StructuralFrame","MeshInstance3D",true,false):
		frame.material_override = paint
		var leaf := frame.get_parent().get_node_or_null("SashHinge/SashJoinery") as MeshInstance3D
		if leaf:
			leaf.material_override = paint
	for pane in shell.find_children("Babai_Window*_Glass","MeshInstance3D",true,false):
		if pane.has_meta("babaiOperableGlass"):
			pane.material_override = glass

func _snowbanks(world: Node) -> void:
	var banks := world.get_node_or_null("Act1CoreWorldGreybox/MainStreetSnowBanks")
	if not banks:
		return
	var surface := ShaderMaterial.new()
	surface.shader = preload("winter_bank.gdshader")
	surface.set_shader_parameter("atlas",preload("snow_fields.png"))
	surface.set_shader_parameter("crystals",preload("res://assets/textures/painterly/snow_micro_normal.png"))
	for bank in banks.find_children("StreetBank*","MeshInstance3D",true,false):
		if bank.has_meta("snowBankRoute"):
			bank.material_override = surface

func _orchard(world: Node) -> void:
	var variants := {}
	var count := 0
	var core := world.get_node("Act1CoreWorldGreybox")
	for pattern in ["BranchSkeletonLOD0","Winter*_LOD0"]:
		for part in core.find_children(pattern,"MeshInstance3D",true,false):
			if not part.mesh:
				continue
			var kind := str(part.get_parent().get_meta("winterVariant",part.get_parent().get_meta("plantVariant","")))
			if part.material_overlay or not ("Birch" in kind or "Pine" in kind or "Spruce" in kind or "Oak" in kind or "Willow" in kind or "Aspen" in kind):
				continue
			var tile := 0 if "Birch" in kind else (1 if "Pine" in kind or "Spruce" in kind else (2 if "Willow" in kind or "Oak" in kind else 3))
			if not variants.has(tile):
				var bark := ShaderMaterial.new()
				bark.shader = preload("orchard.gdshader")
				bark.set_shader_parameter("bark",load("res://assets/babai_evening/bark.png"))
				bark.set_shader_parameter("origin",Vector2(tile%2,tile>>1)*.5)
				variants[tile] = bark
			trunks.append(part)
			bark_materials.append(variants[tile])
			count += 1
	set_meta("bark_surfaces",count)
