extends "res://scenes/valley/valley.gd"

const HEART=Vector2(3.5,46)
const START=Vector2(17,72.8)
const LANES=[-10.,17.]
const FENCE=1.32
var atlas_tiles={}

var tv_pos=Vector3.ZERO
var flames=[]
var shift=preload("dusk_shift.gd").new()
var dread=0.
var comb_taken=false
var comb_origin:Vector2
const Lamp=preload("dusk_lantern.gd")

var clock_time=0.
var trails=[]
var moving_lamps=[]
var dusk_env:Environment
const LANTERN=preload("res://assets/generated/summer_lantern.glb")

func _ready():
	_resolution(false)
	for unused in [atlas,hint,trip,car]: unused.free()
	rng.seed=18071994
	add_child(terrain_body)
	_daylight()
	_network()
	_grade()
	_material_tiles()
	_models()
	_settle()
	preload("dusk_frontage.gd").build(self)
	_pond_walk()
	preload("dusk_brush.gd").new().build(self)
	_woods()
	_far_shore()
	preload("dusk_windows.gd").apply(self)
	_landscape()
	for node in get_children():
		if node is MeshInstance3D and node.material_override is ShaderMaterial and node.material_override.shader.resource_path.ends_with("ground.gdshader"):
			var ground=node.material_override
			ground.set_shader_parameter("dusk",true)
			var name_map={"soil":"soil","grass":"turf","stone":"gravel","litter":"litter"}
			for k in name_map:
				ground.set_shader_parameter(k,atlas_tiles[name_map[k]])
	# Keep the distant forest out of the near lantern shadow passes.
	_partition()
	_publish()
	shift.bind(self)
	var garden_meshes=[]
	for j in 5: garden_meshes.append(pieces["flower_"+str(j)])
	for node in get_children():
		if not node is MultiMeshInstance3D: continue
		var mesh=node.multimesh.mesh
		if mesh==pieces.needles or mesh==pieces.willow:
			if node.multimesh.get_aabb().get_center().distance_to(_point(HEART))>51.:
				node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		elif mesh==pieces.bush or mesh==pieces.rush:
			node.visibility_range_end=38.
			node.visibility_range_end_margin=4.
			node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		elif mesh==pieces.nail_head:
			node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
			node.visibility_range_end=9.
		elif mesh==pieces.grass or mesh==pieces.pebble or mesh in garden_meshes:
			node.visibility_range_end=26.
			node.visibility_range_end_margin=3.
	_controls()
	add_child(preload("dusk_pond.gd").new())
	add_child(preload("dusk_motion.gd").new())
	add_child(preload("dusk_audio.gd").new())
	add_child(preload("dusk_listening.gd").new())
	print("Dusk | homes=",lots.size()," tv=",tv_pos," pier=",pier_start)

func _daylight(install=true):
	super._daylight(install)
	var sun=get_child(1)
	var env=get_child(2).environment
	dusk_env=env
	sun.rotation_degrees=Vector3(-13,126,0)
	sun.directional_shadow_mode=DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	sun.directional_shadow_max_distance=37.
	sun.light_energy=.33
	sun.light_color=Color("93b6ef")
	sun.shadow_normal_bias=.63
	sun.light_angular_distance=.0
	var sky=env.sky.sky_material
	sky.set_shader_parameter("key_direction",sun.basis.z)
	sky.set_shader_parameter("sky_top",Color("11274d"))
	sky.set_shader_parameter("ground_horizon",Color("425579"))
	sky.set_shader_parameter("ground_bottom",Color("171c23"))
	sky.set_shader_parameter("sky_horizon",Color("ab6861"))
	sky.set_shader_parameter("cloud_tint",Color("514967"))
	sky.set_shader_parameter("sun_angle",.19)
	sky.set_shader_parameter("key_color",Color("96afca"))
	sky.set_shader_parameter("key_energy",.42)
	env.ambient_light_color=Color("a7c2ef")
	env.ambient_light_energy=.134
	env.ssao_radius=.73
	env.ssao_intensity=2.64
	env.ssao_light_affect=.26
	env.adjustment_saturation=.91
	env.adjustment_contrast=1.03
	env.fog_light_color=Color("465d7c")
	env.fog_density=.0042
	env.fog_sky_affect=.08
	env.glow_enabled=true
	env.glow_intensity=.92
	env.glow_bloom=.009
	env.glow_hdr_threshold=1.16
	env.tonemap_exposure=.86
	env.ssr_enabled=true
	env.ssr_max_steps=42
	env.ssr_depth_tolerance=.19
	env.volumetric_fog_enabled=true
	env.volumetric_fog_density=.002
	env.volumetric_fog_length=76.
	env.volumetric_fog_albedo=Color("9197b2")
	env.volumetric_fog_sky_affect=.08
	env.ssil_enabled=false
	get_viewport().use_taa=true
	get_viewport().screen_space_aa=Viewport.SCREEN_SPACE_AA_DISABLED

func _network():
	mask.fill(Color(10,10,0))
	# Four pairs of facing gardens per lane, with one continuous gap to the water.
	for x in LANES:
		_road(1.26,[Vector2(x,74),Vector2(x,18)])
	for z in [18.,74.]:
		_road(1.12,[Vector2(-10,z),Vector2(3,z+(.45 if z>46 else -.45)),Vector2(17,z)])
	_road(1.22,[Vector2(-10,46),Vector2(17,46),Vector2(35,46)])
	for x in LANES:
		for z in [18.,74.]:
			var end=Vector2(x,z+(-8 if z<46 else 8))
			trails.append([Vector2(x,z),end])
			_stroke(Vector2(x,z),end,.51,false)

func _grade():
	heights.resize(SIDE*SIDE)
	for z in SIDE:
		for x in SIDE:
			var p=Vector2(x-HALF,z-HALF)
			var terrace=3.45-.022*p.x+.27*sin(p.y*.095)+.11*sin(p.x*.31)
			var blend=max(smoothstep(29,48,p.x),smoothstep(34,63,absf(p.y-46)),smoothstep(25,60,-p.x))
			var distance=p.length()
			var ridge=smoothstep(156.,242.,distance)
			var rough=1.6*sin(.21*x+.32*z)+1.2*cos(.94*z-.35*x)+.67*sin(.53*x-1.6*z)
			heights[z*SIDE+x]=lerpf(terrace,_natural(p),blend)*(1.-ridge*.56)+ridge*rough
	for x in LANES:
		for z in [26.,38.,54.,66.]:
			for side_sign in [-1,1]:
				var f=Vector2(side_sign,0)
				var edge=Vector2(x,z)-f*FENCE
				var p=edge-f*5.45
				lots.append({"p":p,"front":f,"fence_edge":edge})
				_pad(p,4.7)
				var gate=edge+f.orthogonal()*4.15
				_stroke(gate+f*FENCE,gate-f*9.55,.47,false)
	# Keep the downhill walk to the jetty gradual, including its shoulders.
	for x in range(30,49):
		var grade=lerpf(_at(Vector2(29,46)),_at(Vector2(49,46)),(x-29)/20.)
		for z in range(41,52):
			var idx=(z+HALF)*SIDE+x+HALF
			heights[idx]=lerpf(grade,heights[idx],smoothstep(1.25,5.,absf(z-46)))

func _settle():
	for i in lots.size():
		var p=lots[i].p
		var f=lots[i].front
		var side=f.orthogonal()
		var angle=atan2(f.x,f.y)
		var key="hero" if i in [1,2,5,8,11,14] else "house"
		var size=8.5 if key=="hero" else 7.72+.35*sin(i*1.52)
		var centre=p-side*1.46+f*(.28*sin(i*1.8))
		_place(key,centre,angle,size/bounds[key].size.x,true)
		shift.register_house(batches[key].xf[-1],_point(centre,-.04))
		var shed="barn" if i%3 else "shed"
		var utility=p+side*4.44-f*4.26
		_place(shed,utility,angle,2.88/maxf(bounds[shed].size.x,bounds[shed].size.z),true)
		var edge=lots[i].fence_edge
		var paint=COLORS[(i*3+floori(i/4.))%COLORS.size()]
		preload("dusk_fences.gd").build(self,i,edge,side,f,paint)
		var gate=edge+side*4.15
		for j in 7:
			var step=gate-f*(.32+j*.37)
			_box(_point(step,.012),Vector3(.88,.055,.34),"806956" if j%2 else "745d4d",Basis(UP,angle))
		if i%3!=1:
			_lantern(_point(edge+side*3.45,1.275),i)
		else:
			var post=edge+side*4.85
			_box(_point(post,1.15),Vector3(.122,2.32,.122),"68513a")
			_box(_point(post-side*.24,2.29),Vector3(.68,.1,.11),"4c392a",Basis(UP,angle))
			_pendant(post-side*.47)
		# Crowns lean over the path, leaving the full pedestrian opening clear.
		var trunk=edge-side*(5.48 if key=="hero" else 5.12)-f*(.86+.25*sin(i))
		if i not in [2,7,9,12]:
			_tree(trunk,7.3+1.6*cos(i*2.7))
			_solid(_point(trunk,1.6),Vector3(.27,3.4,.27))
		if i%2==0:
			_place("logs",gate-f*6.7+side*.96,angle,.51)
		# Backyard partitions and hedges at the ends of each terrace.
		var back=edge-f*11.6
		_fence(back-side*6,back+side*6,paint,1.31,false)
		if absf(edge.y-46+6*side.y)>23.9 or is_equal_approx(absf(edge.y-46+6*side.y),2.):
			_fence(edge+side*6,back+side*6,paint,1.13,true)
	for trail in trails:
		var end=trail[1]
		_fence(end-Vector2(2.4,0),end+Vector2(2.4,0),"675345",1.3,false)
		for j in 6:
			_tree(end+Vector2((j-2.5)*1.76,signf(end.y-46)*3),10.+j*.87,true)
	preload("dusk_gardens.gd").build(self)

func _verge():
	preload("dusk_verge.gd").build(self)

func _window_light(pane, i, shade):
	shift.add_spill(self,pane,i,shade)

func _light(p,r,e):
	var light=OmniLight3D.new()
	light.position=p
	light.light_color=Color("ffab55")
	light.light_energy=e
	light.omni_range=r
	light.distance_fade_enabled=true
	light.distance_fade_begin=28.
	light.distance_fade_length=16.
	light.light_volumetric_fog_energy=.42
	add_child(light)
	return light

func _lantern(base,i):
	_box(base-UP*.09,Vector3(.25,.22,.25),"594023")
	Lamp.mount(self,LANTERN,base)
	var f:Vector2=lots[i].front
	var lamp=_light(base+UP*.126+Vector3(f.x,0,f.y)*.083,5.35,1.8)
	lamp.light_color=Color("ff8e36") if i%2 else Color("ffc46e")
	lamp.shadow_enabled=true
	lamp.shadow_opacity=.58
	lamp.distance_fade_shadow=8.
	lamp.distance_fade_begin=12.
	lamp.distance_fade_length=6.
	lamp.shadow_bias=.046
	lamp.shadow_normal_bias=.34
	lamp.shadow_blur=1.64
	flames.append(lamp)

func _woods():
	for i in 440:
		var p=HEART+Vector2.from_angle(rng.randf_range(0,TAU))*rng.randf_range(24,70)
		if _field(p).r<3. or _field(p).g<1.4 or _at(p)<WATER+.4 or p.distance_to(POND)<64: continue
		var clear=true
		for lot in lots:
			if p.distance_to(lot.p)<8.6: clear=false
		if not clear: continue
		_tree(p,rng.randf_range(8,21),i%4!=0)
		if p.distance_to(HEART)<95: _solid(_point(p,2),Vector3(.38,4.6,.38))
		if i%3==0: _place("bush",p+Vector2.ONE,i,1.2)

func _controls():
	mode=1
	add_child(driver)
	var col=CollisionShape3D.new()
	col.shape=CapsuleShape3D.new()
	col.shape.radius=.29
	col.shape.height=1.77
	col.position.y=.89
	driver.add_child(col)
	driver.floor_snap_length=.38
	driver.position=_point(START,.06)
	add_child(camera)
	camera.current=true
	yaw=.065
	camera.fov=64
	camera.far=350
	camera.position=driver.position+UP*1.63
	Input.mouse_mode=Input.MOUSE_MODE_CAPTURED

func _resolution(ultra):
	get_window().content_scale_mode=Window.CONTENT_SCALE_MODE_VIEWPORT
	get_window().content_scale_aspect=Window.CONTENT_SCALE_ASPECT_KEEP
	get_window().content_scale_size=Vector2i(3840,2160) if ultra else Vector2i(1920,1080)

func _input(ev):
	if ev is InputEventKey and ev.pressed and not ev.echo and ev.physical_keycode==KEY_F4:
		_resolution(get_window().content_scale_size.x<3840)
	if ev is InputEventKey and ev.pressed and ev.physical_keycode==KEY_ESCAPE:
		Input.mouse_mode=Input.MOUSE_MODE_VISIBLE
	if ev is InputEventMouseButton: Input.mouse_mode=Input.MOUSE_MODE_CAPTURED
	if ev is InputEventMouseMotion and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED:
		yaw-=ev.relative.x*.002
		pitch=clampf(pitch-ev.relative.y*.002,-1.45,1.45)

func _safe(p:Vector2):
	var village=Rect2(-31,5,69,82).has_point(p)
	var bank=p.x>30 and p.x<63 and absf(p.y-46)<13
	return (village or bank) and (_on_pier(p) or _at(p)>WATER+.21)

func _physics_process(dt):
	clock_time+=dt
	var p=Vector2(driver.position.x,driver.position.z)
	var target=smoothstep(2.,48.,p.distance_to(comb_origin)) if comb_taken else 0.
	dread=lerpf(dread,target,1.-exp(-dt*1.32))
	if absf(dread-target)<.00025: dread=target
	shift.update(self,dt)
	for item in moving_lamps:
		var gust=sin(clock_time*1.1+item.position.x)*.012
		item.apply_torque(Vector3(0,0,gust))
	for i in flames.size():
		var dim=smoothstep(.17+.14*cos(i*4.3),.82,dread)
		var flicker=.12*sin(clock_time*9+i)+.09*sin(clock_time*17.3+i*8)
		flames[i].light_energy=(1.88+flicker)*(1.-dim*.88)

func _material_tiles():
	# One image per family. Crop the joins before mipmap generation, so even
	# distant objects never pick up neighbouring atlas colours.
	var family={"wood":["pine","paint","zinc","stone"],"earth":["soil","turf","litter","gravel"],"living":["leaf","bark","glass","linen"]}
	for key in family:
		var path=LOCAL+"dusk_"+key+".png"
		var image=load(path).get_image() if ResourceLoader.exists(path) else Image.load_from_file(path)
		if image.is_compressed(): image.decompress()
		var half_size=image.get_size()/2
		for i in 4:
			var origin=Vector2i(i%2,i/2)*half_size+Vector2i(5,5)
			var tile=image.get_region(Rect2i(origin,half_size-Vector2i(10,10)))
			tile.generate_mipmaps()
			atlas_tiles[family[key][i]]=ImageTexture.create_from_image(tile)

func _models():
	super._models()
	var pine=preload("res://assets/models/act1/urman_winter_pine_meshy_v1.glb").instantiate()
	var mesh=pine.find_child("WinterPine_LOD1",true,false).mesh.duplicate()
	var foliage=ShaderMaterial.new()
	foliage.shader=preload("dusk_pine.gdshader")
	foliage.set_shader_parameter("bark_tile",atlas_tiles.bark)
	foliage.set_shader_parameter("shoot",atlas_tiles.leaf)
	foliage.set_shader_parameter("needles",preload("res://assets/models/act1/urman_winter_pine_meshy_v1_texture_0.png"))
	foliage.set_shader_parameter("detail",preload("res://assets/models/act1/urman_winter_pine_meshy_v1_normal.png"))
	mesh.surface_set_material(0,foliage)
	pieces["needles"]=mesh
	bounds["needles"]=mesh.get_aabb()
	pine.free()
	_catalog("../photoworlds/W02/summer-willow-near-2k-v1",{"willow":"SummerWillow_LOD0"},true)
	var grain=ShaderMaterial.new()
	grain.shader=preload("dusk_wood.gdshader")
	grain.set_shader_parameter("planks",atlas_tiles.pine)
	grain.set_shader_parameter("old",atlas_tiles.paint)
	grain.set_shader_parameter("grain_normal",preload("res://assets/materials/act1/painted_palisadnik_pbr_v1/normal.png"))
	unit.material=grain
	preload("dusk_surfaces.gd").apply(self)

func _tree(p:Vector2,h:float,wood=false):
	if p.distance_to(HEART)>106: return
	for lot in lots:
		if p.distance_to(lot.p)<4.9: return
	if _field(p).r<1.6 or _field(p).g<.8: return
	var key="needles" if wood or p.distance_to(HEART)>80 else "willow"
	_place(key,p,rng.randf_range(0,TAU),h/bounds[key].size.y)

func _pendant(p):
	var hook=_point(p,2.1)
	_box(hook+UP*.11,Vector3(.11,.24,.11),"564233")
	var body=RigidBody3D.new()
	body.position=hook-UP*.166
	body.mass=.72
	body.angular_damp=.7
	Lamp.mount(body,LANTERN,-UP*.166)
	var shape=CollisionShape3D.new()
	shape.shape=CapsuleShape3D.new()
	shape.shape.radius=.092
	shape.shape.height=.32
	body.add_child(shape)
	add_child(body)
	var joint=PinJoint3D.new()
	joint.position=hook
	add_child(joint)
	joint.node_a=joint.get_path_to(body)
	body.apply_impulse(Vector3(.045,0,.03))
	moving_lamps.append(body)
	var glow=_light(body.position-UP*.051,4.6,1.58)
	glow.reparent(body)

func _far_shore():
	# Dark crowns break the distant ridge above the low fog bank.
	var local=RandomNumberGenerator.new()
	local.seed=1338
	for j in 146:
		var theta=local.randf_range(-1.48,1.48)
		var p=POND+Vector2.from_angle(theta)*local.randf_range(69,102)
		if _at(p)<WATER+.4: continue
		var h=local.randf_range(9.,19.)+sin(theta*8.)*2.
		_place("needles",p,local.randf_range(0,TAU),h/bounds["needles"].size.y)
	var foot=Vector3(pier_start.x,_at(pier_start)+.315,pier_start.y+1.06)
	var warm=_light(foot+UP*.118,4.,1.4)
	warm.light_color=Color("ff993b")
	Lamp.mount(self,LANTERN,foot)

func _partition():
	var cells={}
	for batch in batches.values():
		var key=batch.kind
		var step=10. if key in ["board","hero","house","shed","barn"] else 18.
		for i in batch.xf.size():
			var xf:Transform3D=batch.xf[i]
			var id=key+str(Vector2i(floori(xf.origin.x/step),floori(xf.origin.z/step)))
			if not cells.has(id): cells[id]={"kind":key,"xf":[],"colors":[]}
			cells[id].xf.append(xf)
			cells[id].colors.append(batch.colors[i])
	batches=cells
