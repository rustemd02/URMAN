extends "res://scenes/valley/valley.gd"
## Shared winter terrain. Campaign mode takes ownership of no save, camera or player.
const PASS_Z = 352.
const EXTENT = 800
const GRID = 801
const SPAN = 1601
const BRIDGE = 72.
const RAVINE = -460.
const LAKE = Vector2(206,65)
const JUNCTION = Vector2(72,-160)
const ENTRY = Vector2(-1,133)
const SNOW = "dae5f4"
const LAMPS = "ffd79c"
const START = 0
const BANK = 1
const FOREST = 2
var home=Vector2(-19,104)
var market=Vector2(45,-23)
var low=OS.get_environment("URMAN_LOW")=="1"
var landmarks={
	"babai":[home,PI/2,17.], "milash":[market,0.,20.],
	"mosque":[Vector2(-122,-51),deg_to_rad(15.1725),17.],
	"school":[Vector2(-68,22),PI,18.], "club":[Vector2(-33,23),PI,16.],
	"office":[Vector2(20,19),PI,14.], "fap":[Vector2(55,21),PI,14.],
	"police":[Vector2(95,-222),-PI/2,15.], "bakery":[Vector2(50,-245),PI/2,14.],
	"post":[Vector2(19,-22),0.,10.],"council":[Vector2(-105,21),PI,10.],
	"dairy":[Vector2(-43,-251),0.,19.],"forestry":[Vector2(146,-338),0.,17.]
}
var monuments=[Vector2(-32,-22),Vector2(-56,-20),Vector2(-80,-19)]
var zirat=Vector2(-216,-80)
var sites=[]
var night=true
var lamp_positions=[]
var lights=[]
var river_gate=Node3D.new()
var woods_gate=Node3D.new()
var level=START
var notice=Label.new()
var tip_time=0.
var status_text=""
var road_length=0.
var ready_for_input=false
var skidding=0.
var air_node
var tyre_pool
var tyre_cursor=0
var last_stamp=Vector3.ZERO
var land_shader
var sun_light
var sky_env
var map_open=false
var overview
var parked
var start_ms=Time.get_ticks_msec()
var delivery=0
var light_timer=0.
var hud_timer=0.
var beams=[]
var visibility=[]
var frame_window=0.
var frame_count=0
var render_step=0
var campaign=false
var in_menu=false
var live_player
var live_car
var minimap
var boot=CanvasLayer.new()
var loading=Label.new()

func _progress(step:int,description:String):
	loading.text="К А Р А   –   У Р М А Н\n\n"+description+"    "+str(step)+" / 6"
	# Yield across a full frame, including when called during scene startup.
	await get_tree().process_frame
	await get_tree().process_frame

func _ready():
	boot.layer=50
	add_child(boot)
	var paper=ColorRect.new()
	paper.color=Color("111e31")
	boot.add_child(paper)
	paper.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	paper.add_child(loading)
	loading.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	loading.vertical_alignment=VERTICAL_ALIGNMENT_CENTER
	loading.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER
	loading.add_theme_font_size_override("font_size",32)
	loading.add_theme_color_override("font_color",Color("ffdbab"))
	await _progress(1,"Дороги и перевал")
	rng.seed=16021990
	terrain_body.set_meta("footstepSurface","snow_packed")
	add_child(terrain_body)
	add_child(river_gate)
	add_child(woods_gate)
	_daylight()
	_network()
	await _progress(2,"Рельеф и участки")
	_grade()
	await _progress(3,"Старая улица и Заречье")
	_models()
	_settle()
	await _progress(4,"Снег и берега")
	_landscape()
	_channels()
	preload("res://scenes/valley/roadside.gd").new().build(self)
	_barriers()
	await _progress(5,"Дома и интерьеры")
	landmarks.bath=[Vector2(-30,109),0.,4.]
	landmarks.zirat=[zirat,PI/2,11.]
	if not campaign: _load_public()
	await _progress(6,"Свет, машины и звук")
	_publish()
	if campaign:
		add_to_group("winter_valley")
		# Keep only the real game's player, cameras, audio and fleet.
		camera.free()
		driver.free()
		car.free()
		hint.free()
		notice.free()
		driver=live_player
		camera=get_viewport().get_camera_3d()
		mode=1
		_air()
	else:
		_controls()
		_interface()
		_vehicles()
		_air()
		_arrival()
	minimap=preload("res://scenes/valley/radar.gd").new()
	var hud=CanvasLayer.new()
	hud.layer=2
	add_child(hud)
	hud.add_child(minimap)
	minimap.setup(self)
	boot.queue_free()
	ready_for_input=true
	print("winter-ready mode=",mode," parked=",parked!=null," homes=",lots.size()," road_m=",roundi(road_length)," low=",low," ms=",Time.get_ticks_msec()-start_ms)

func _daylight(_install=true):
	super._daylight(not campaign)
	if campaign: sky_env=sky_env_override
	for node in get_children():
		if node is DirectionalLight3D: sun_light=node
		if node is WorldEnvironment: sky_env=node.environment
	sun_light.rotation_degrees=Vector3(-11,-118,0)
	sky_env.tonemap_mode=Environment.TONE_MAPPER_FILMIC
	sky_env.tonemap_white=4.8
	sky_env.fog_sky_affect=.07
	sky_env.glow_intensity=.56
	sky_env.glow_hdr_threshold=1.18
	sky_env.glow_hdr_scale=1.35
	sky_env.glow_bloom=.009
	sky_env.adjustment_saturation=1.13
	sky_env.adjustment_contrast=1.115
	_time_of_day()
	_quality()

func _quality():
	render_step=0
	frame_window=0.
	frame_count=0
	if not campaign: get_viewport().scaling_3d_scale=.76 if low else 1.
	sun_light.directional_shadow_max_distance=36 if low else 74
	sun_light.directional_shadow_mode=DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	sun_light.shadow_blur=1.14
	sky_env.glow_enabled=not low
	sky_env.ssao_enabled=false
	sky_env.ssao_intensity=1.35
	sky_env.ssao_radius=.72
	if land_shader: land_shader.set_shader_parameter("simple",low)
	for band in visibility:
		band[0].visibility_range_end=band[2] if low else band[1]

func _time_of_day():
	if land_shader: land_shader.set_shader_parameter("evening",night)
	var mat=sky_env.sky.sky_material
	sun_light.light_color=Color("ffcca0") if not night else Color("7d9de5")
	sun_light.light_energy=.76 if night else 1.43
	sky_env.ambient_light_color=Color("93b3eb") if night else Color("adc7f6")
	sky_env.ambient_light_energy=.23 if night else .46
	sky_env.fog_density=.0049 if night else .0033
	sky_env.fog_light_color=Color("617799") if night else Color("c6cfe1")
	sky_env.fog_sun_scatter=.08 if night else .29
	sky_env.tonemap_exposure=1.14 if night else 1.02
	for key in {"sky_top":0,"sky_horizon":0,"ground_horizon":0,"cloud_tint":0,"key_color":0}:
		var dusk={"sky_top":"3b6096","sky_horizon":"ffe2c2","ground_horizon":"d5c6cf","cloud_tint":"f6cfc783","key_color":"ffce9c"}
		var blue={"sky_top":"102541","sky_horizon":"ffbb8b","ground_horizon":"6187ac","cloud_tint":"956782ae","key_color":"aacaff"}
		mat.set_shader_parameter(key,Color(blue[key] if night else dusk[key]))
	mat.set_shader_parameter("key_direction",sun_light.basis.z)
	mat.set_shader_parameter("season_clouds",0)
	mat.set_shader_parameter("key_energy",.4 if night else 1.4)
	mat.set_shader_parameter("sun_angle",2.4)

# One field per metre for packed snow and narrow footpaths. The mesh has a
# two-metre pitch, with physics sharing its exact elevations.
func _field(p:Vector2):
	return mask.get_pixel(clampi(roundi(p.x)+EXTENT,0,SPAN-1),clampi(roundi(p.y)+EXTENT,0,SPAN-1))

func road_grip(p:Vector2):
	# A tyre patch crosses the road boundary continuously, even where the
	# visual field is sampled at a coarser one-metre spacing.
	var a=p.floor()
	var f=p-a
	var edge=lerpf(lerpf(_field(a).r,_field(a+Vector2.RIGHT).r,f.x),lerpf(_field(a+Vector2.DOWN).r,_field(a+Vector2.ONE).r,f.x),f.y)
	return 1.-smoothstep(-.78,1.05,edge)

func _stroke(a:Vector2,b:Vector2,r:float,asphalt=true):
	var ab=b-a
	var l=maxf(.001,ab.length_squared())
	var lo=a.min(b)-Vector2.ONE*(r+3)
	var hi=a.max(b)+Vector2.ONE*(r+3)
	for z in range(maxi(-EXTENT,floori(lo.y)),mini(EXTENT,ceili(hi.y))):
		for x in range(maxi(-EXTENT,floori(lo.x)),mini(EXTENT,ceili(hi.x))):
			var q=Vector2(x,z)-a
			var d=(q-ab*clampf(q.dot(ab)/l,0,1)).length()-r
			var c=mask.get_pixel(x+EXTENT,z+EXTENT)
			if asphalt: c.r=minf(c.r,d)
			else: c.g=minf(c.g,d)
			mask.set_pixel(x+EXTENT,z+EXTENT,c)

func _network():
	mask=Image.create(SPAN,SPAN,false,Image.FORMAT_RGH)
	mask.fill(Color(10,10,0))
	# High street, the home turn, the crossing. Side loops follow the contours.
	_road(7.4,[Vector2(-248,-30),Vector2(-198,-5),Vector2(-124,1),Vector2(-64,0),Vector2.ZERO,Vector2(72,0),Vector2(125,-5),Vector2(190,-43),Vector2(255,-39)])
	_road(6.6,[Vector2(0,0),Vector2(-1,62),Vector2(0,106),Vector2(-4,152),Vector2(-42,198),Vector2(-64,265),Vector2(-20,310),Vector2(46,PASS_Z-1),Vector2(47,PASS_Z+64)])
	_road(6.9,[Vector2(72,0),Vector2(74,-69),Vector2(72,-119),JUNCTION,Vector2(72,-208),Vector2(72,-265),Vector2(110,-311),Vector2(103,-360),Vector2(85,-405)])
	_road(5.8,[Vector2(-198,-5),Vector2(-221,55),Vector2(-178,104),Vector2(-118,94),Vector2(-66,64),Vector2(-1,62),Vector2(67,66),Vector2(111,31),Vector2(125,-5)])
	_road(5.7,[Vector2(-124,1),Vector2(-118,49),Vector2(-118,94),Vector2(-139,146),Vector2(-123,194),Vector2(-42,198),Vector2(67,188),Vector2(109,137),Vector2(111,31)])
	_road(5.2,[Vector2(-248,-30),Vector2(-280,12),Vector2(-291,92),Vector2(-258,151),Vector2(-202,189),Vector2(-139,146),Vector2(-4,152),Vector2(109,137),Vector2(169,163),Vector2(263,152),Vector2(295,90),Vector2(292,14),Vector2(255,-39)])
	_road(5.2,[Vector2(-64,265),Vector2(11,249),Vector2(76,274),Vector2(133,253),Vector2(181,220),Vector2(232,199),Vector2(263,152)])
	_road(5.3,[Vector2(72,-265),Vector2(9,-239),Vector2(-64,-223),Vector2(-124,-243),Vector2(-164,-300),Vector2(-113,-338),Vector2(-36,-333),Vector2(110,-311),Vector2(186,-311),Vector2(202,-261),Vector2(162,-231),Vector2(72,-208)])
	_road(4.6,[Vector2(-64,-223),Vector2(-52,-282),Vector2(-36,-333)])
	_road(4.8,[Vector2(-198,-5),Vector2(-193,-35),Vector2(-191,-69),Vector2(-198,-96)])
	_road(4.8,[Vector2(-124,1),Vector2(-96,-55),Vector2(-61,-76),Vector2(9,-68),Vector2(74,-69),Vector2(190,-43)])
	_road(4.9,[Vector2(-202,189),Vector2(-184,237),Vector2(-134,279),Vector2(-64,265)])
	_road(4.7,[Vector2(-258,151),Vector2(-227,117),Vector2(-178,104)])
	_road(4.5,[Vector2(67,188),Vector2(124,211),Vector2(181,220)])
	for road in roads: road_length+=road.get_baked_length()
	_stroke(Vector2(33,-11),Vector2(56,-11),6.4)
	for x in [32,57]: _stroke(Vector2(x,-10),Vector2(x,0),3.7)
	_stroke(Vector2(-4,99),Vector2(-20,99),2.2)
	for center in monuments:
		var p=center+Vector2(3.844 if center==monuments[2] else 0.,0.)
		_stroke(p,Vector2(p.x,0),1.37,false)
	_stroke(Vector2(85,-405),Vector2(70,-442),1.8,false)
	_stroke(Vector2(70,-476),Vector2(89,-550),1.4,false)

func _river_z(x:float):
	return -160.+(17.*sin((x-72.)*.019)+6.*sin((x-72.)*.044))*smoothstep(12,94,absf(x-72.))

func _ravine_z(x:float):
	return RAVINE+sin((x-70.)*.016)*18.

func _lake_distance(p:Vector2):
	return ((p-LAKE)/Vector2(62,67)).length()+.038*sin(p.x*.174)+.035*sin(p.y*.117)

func _natural(p:Vector2):
	var x=p.x
	var z=p.y
	var hills=3.1*sin(.015*x+.008*z)+2.7*sin(.023*z+.003*x)
	var ridge=15.*exp(-((p-Vector2(-280,131))/108).length_squared())
	var rim=smoothstep(324.,705.,p.length())*(26.+9.*sin(.019*x)*cos(.023*z)+6.*sin(.041*z+.004*x))
	var h=8.3+hills+ridge+rim+4.8*sin(x*.008)*sin(z*.013)
	var lake=_lake_distance(p)
	h=lerpf(2.,h,smoothstep(.98,1.66,lake))
	var r=absf(z-_river_z(x))
	h=lerpf(1.8-x*.004,h,smoothstep(13.,51.,r))
	h-=(1.-smoothstep(7.5,12.5,r))*4.6
	# Leave level abutments either end of the crossing.
	if absf(x-BRIDGE)<21:
		var wt=(1.-smoothstep(9.,21.,absf(x-BRIDGE)))*(1.-smoothstep(23,58,r))*smoothstep(11,17,r)
		h=lerpf(h,4.,wt)
	var v=absf(z-_ravine_z(x))
	h=lerpf(15.,h,smoothstep(15.,48.,v))
	h-=19.*(1.-smoothstep(4.,15.,v))
	# Keep wheelbase and capsule on a continuous, level run-in at all four seams.
	if absf(x-BRIDGE)<=8 and r>=16 and r<=24: h=4.
	if absf(x-70)<=4 and absf(z-RAVINE)>=14 and absf(z-RAVINE)<=21: h=15.
	return h

func _at(p:Vector2):
	var q=((p+Vector2.ONE*EXTENT)*.5).clamp(Vector2.ZERO,Vector2.ONE*(GRID-1.001))
	var i=floori(q.y)*GRID+floori(q.x)
	var dx=q.x-floorf(q.x)
	var dz=q.y-floorf(q.y)
	if dx+dz<=1.: return heights[i]+(heights[i+1]-heights[i])*dx+(heights[i+GRID]-heights[i])*dz
	return heights[i+GRID+1]+(heights[i+GRID]-heights[i+GRID+1])*(1.-dx)+(heights[i+1]-heights[i+GRID+1])*(1.-dz)

func _pad(p:Vector2,rad:float):
	var base=_at(p)
	for z in range(floori((p.y-rad-7)*.5),ceili((p.y+rad+7)*.5)):
		for x in range(floori((p.x-rad-7)*.5),ceili((p.x+rad+7)*.5)):
			var i=(z+400)*GRID+x+400
			var q=Vector2(x,z)*2
			var d=q.distance_to(p)
			# Leave a continuous crown on the asphalt between neighbouring lots.
			var flatten=1.-smoothstep(rad,rad+6,d)
			if rad<7.: flatten*=smoothstep(-.55,3.8,_field(q).r)
			heights[i]=lerpf(heights[i],base,flatten)

func _vacant(p:Vector2,r:float):
	for site in sites:
		if p.distance_squared_to(site.p)<(site.r+r)*(site.r+r): return false
	return true

func _grade():
	heights.resize(GRID*GRID)
	for z in GRID:
		for x in GRID:
			heights[z*GRID+x]=_natural(Vector2(x*2-EXTENT,z*2-EXTENT))
	for entry in landmarks.values():
		var p=entry[0]
		sites.append({"p":p,"r":entry[2]})
		_pad(p,entry[2]-3)
	for p in monuments+[zirat]:
		sites.append({"p":p,"r":19 if p==zirat else 12})
		_pad(p,17 if p==zirat else 10)
	# Fill old streets first, leaving the western hill and lakeside as scenic stretches.
	var near_count=0
	var far_count=0
	for index in [1,0,3,10,7,2,4,8,5,12,6,11,13]:
		var path=roads[index]
		for hand in [-1,1]:
			var s=rng.randf_range(12,19)
			while s<path.get_baked_length()-12:
				var p=path.sample_baked(s)
				var f=(path.sample_baked(s+2)-path.sample_baked(s-2)).normalized().orthogonal()*hand
				s+=rng.randf_range(21.6,23.5)
				p-=f*rng.randf_range(12.4,13.6)
				var far=p.y<_river_z(p.x)
				if (far and far_count>=36) or (not far and near_count>=75): continue
				if absf(p.x-72.)<14. and absf(p.y+126.)<22.: continue
				if absf(p.x)>258 or p.y>248 or p.y< -381 or absf(p.y-_river_z(p.x))<45: continue
				if not _vacant(p,10.6) or _lake_distance(p)<1.31 or _field(p).r<6.9: continue
				var valid=true
				for corner in [-9,9]:
					for depth in [-9,6.6]:
						if _field(p+f.orthogonal()*corner+f*depth).r<1.6: valid=false
				if not valid: continue
				if far: far_count+=1
				else: near_count+=1
				sites.append({"p":p,"r":10.6})
				lots.append({"p":p,"front":f,"far":far})
				_pad(p,6.65)
				var drive=p+f.orthogonal()*6
				_stroke(drive-f*4,drive+f*15,1.62,false)
				_stroke(p+f*4,drive+f*3,.79,false)
	_grade_asphalt()
	# Finish the whole parking apron at the shop sill elevation. Smoothing
	# the street must not lift one corner of a marked bay into the chassis.
	var sill=_at(market)
	for z in range(-26,2,2):
		for x in range(24,68,2):
			var d=(Vector2(x-45,z+14).abs()-Vector2(12,6)).max(Vector2.ZERO).length()
			var i=((z>>1)+400)*GRID+(x>>1)+400
			heights[i]=lerpf(sill,heights[i],smoothstep(0.,8.,d))
	print("winter-plots near=",near_count," far=",far_count)

func _grade_asphalt():
	# Sample the same heightfield that drives the chassis. Smooth the wheel
	# tracks together, including intersections. Keep the deck and banks fixed.
	var cells=PackedInt32Array()
	var blend=PackedFloat32Array()
	for z in range(-400,395,2):
		for x in range(-312,315,2):
			var edge=mask.get_pixel(x+EXTENT,z+EXTENT).r
			if edge>2.7 or absf(z-_river_z(x))<25.: continue
			var p=Vector2(x,z)
			if p.distance_squared_to(market)<17.*17.: continue
			cells.append((400+(z>>1))*GRID+400+(x>>1))
			blend.append(.82*(1.-smoothstep(-.2,2.7,edge)))
	for pass_index in 5:
		var old=heights.duplicate()
		for j in cells.size():
			var i=cells[j]
			var mean=(old[i-1]+old[i+1]+old[i-GRID]+old[i+GRID])*.25
			heights[i]=lerpf(old[i],mean,blend[j])

func _models():
	_catalog("studio/hero-house-dca96d3ded71c6de37f2f03927c08de7",{"hero":""},true)
	_catalog("act1/neighbor-house-a-pbr-v2",{"house":""},true)
	_catalog("act1/neighbor-outbuilding-b-pbr-v1",{"barn":""},true)
	_catalog("act1/neighbor-outbuilding-c-pbr-v1",{"shed":""},true)
	_catalog("agent_b_act1/agentb_village_buildings_kit",{"bath":"Banya_","well":"Well_","clinic":"Fap_","logs":"WoodpileBabai_","gable":"HouseA3_","long":"HouseA7_"},true)
	_catalog("agent_b_act1/agentb_foliage_kit",{"fir":"WinterFarSpruce_1_","rowan":"WinterLightRowan_1_","linden":"WinterFarLinden_1_","spruce":"WinterSpruce_2_","birch":"WinterLightBirch_1_"},true)
	for key in ["house","hero","long","gable","barn","shed","bath","clinic"]:
		var mesh=pieces[key]
		var dark=mesh.duplicate()
		pieces[key+"_dark"]=dark
		for i in mesh.get_surface_count():
			var base=mesh.surface_get_material(i)
			if not base: continue
			var slot=base.resource_name.to_lower()
			var copy=base.duplicate()
			if "glass" in slot or "window" in slot:
				copy.emission_enabled=true
				copy.emission=Color("ffaf5d")
				copy.emission_energy_multiplier=1.65
				mesh.surface_set_material(i,copy)
			elif "roof" in slot and "snow" not in slot:
				copy.albedo_color=Color("cbd8e9")
				copy.albedo_texture=null
				copy.roughness=.94
				mesh.surface_set_material(i,copy)
				dark.surface_set_material(i,copy)
	_woody_models()
	var mat=StandardMaterial3D.new()
	mat.vertex_color_use_as_albedo=true
	mat.roughness=.85
	unit.material=mat
	pieces.board=unit
	var lit=BoxMesh.new()
	var light_mat=ShaderMaterial.new()
	light_mat.shader=Shader.new()
	light_mat.shader.code="shader_type spatial; render_mode unshaded; void fragment(){ ALBEDO=COLOR.rgb; EMISSION=COLOR.rgb*1.72; }"
	lit.material=light_mat
	pieces.lit=lit
	var sphere=SphereMesh.new()
	sphere.radial_segments=9
	sphere.rings=4
	sphere.material=mat
	pieces.drift=sphere

func _glow(p:Vector3,size:Vector3,paint:String,rot=Basis.IDENTITY):
	_batch("lit",Transform3D(rot.scaled_local(size),p),Color(paint).srgb_to_linear())

func _drift(p:Vector2,w:float,h:float,depth:float,angle=0.):
	var rot=Basis(UP,angle).scaled_local(Vector3(w,h,depth))
	_batch("drift",Transform3D(rot,_point(p,-.08)),Color(SNOW).srgb_to_linear())

func _batch(key:String,xf:Transform3D,color=Color.WHITE):
	var step=54 if key.begins_with("palisade") or key in ["brush","board","lit","drift","needles","branch"] else 104
	var id=key+str(Vector2i(floori(xf.origin.x/step),floori(xf.origin.z/step)))
	if not batches.has(id): batches[id]={"kind":key,"xf":[],"colors":[]}
	batches[id].xf.append(xf)
	batches[id].colors.append(color)

func _publish():
	for b in batches.values():
		var mm=MultiMesh.new()
		mm.transform_format=MultiMesh.TRANSFORM_3D
		mm.use_colors=b.kind in ["brush","board","lit","drift","halo","smoke","boot"]
		mm.mesh=pieces[b.kind]
		mm.instance_count=b.xf.size()
		for i in mm.instance_count:
			mm.set_instance_transform(i,b.xf[i])
			if mm.use_colors: mm.set_instance_color(i,b.colors[i])
		var node=MultiMeshInstance3D.new()
		node.multimesh=mm
		if b.kind=="brush":
			node.visibility_range_end=45. if low else 78.
			visibility.append([node,78.,45.])
		elif b.kind in ["boot","halo","smoke","mist"]:
			node.visibility_range_end=156. if b.kind!="boot" else 60.
			node.extra_cull_margin=10.
		elif b.kind.begins_with("palisade"):
			node.visibility_range_end=98. if low else 146.
			visibility.append([node,146.,98.])
		elif b.kind in ["needles","branch"]:
			node.visibility_range_end=68. if low else 96.
			visibility.append([node,96.,68.])
		elif b.kind in ["fir","linden"]:
			node.visibility_range_end=364. if low else 490.
			visibility.append([node,490.,364.])
		elif b.kind in ["drift","board","logs"]:
			node.visibility_range_end=130 if low else 191
			visibility.append([node,191.,130.])
		else:
			node.visibility_range_end=188 if low else 256
			visibility.append([node,256.,188.])
		if b.kind in ["brush","lit","fir","linden","drift","halo","smoke","boot","mist"]: node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(node)
	batches.clear()

func _woody_models():
	for info in [["WinterPine","urman_winter_pine_meshy_v1","needles","fir"],["WinterBirch","urman_winter_birch_meshy_v2","branch","linden"]]:
		var source=load(MODELS+"act1/"+info[1]+".glb").instantiate()
		for lod in [1,2]:
			var stem=source.find_child(info[0]+"_LOD"+str(lod),true,false)
			var key=info[2] if lod==1 else info[3]
			var mesh=stem.mesh.duplicate()
			for i in mesh.get_surface_count():
				var leaf=mesh.surface_get_material(i).duplicate()
				if lod==2:
					leaf.cull_mode=BaseMaterial3D.CULL_DISABLED
					leaf.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR
					leaf.alpha_scissor_threshold=.43
				mesh.surface_set_material(i,leaf)
			pieces[key]=mesh
			bounds[key]=mesh.get_aabb()
		source.free()

func _tree(p:Vector2,h:float,wood=false):
	var key="fir" if wood else ["branch","rowan","needles","branch"][rng.randi_range(0,3)]
	if wood and rng.randf()<.21: key="linden"
	var angle=rng.randf_range(0,TAU)
	if key in ["needles","branch","fir","linden"]:
		_batch(key,Transform3D(Basis(UP,angle).scaled(Vector3.ONE*h),_point(p,-.13)))
	else: _place(key,p,angle,h/maxf(.1,bounds[key].size.y))
	if not wood:
		_solid(_point(p,h*.22),Vector3(.28,h*.52,.28))
		_drift(p,1.66,.47,1.79)

func _settle():
	preload("res://scenes/valley/residential.gd").new().build(self)
	_build_centre()
	_powerlines()
	_woods()
	preload("res://scenes/valley/winter_dress.gd").new().build(self)
	preload("res://scenes/valley/evening.gd").new().compose(self)

func _place_dark(key:String,p:Vector2,angle:float,factor:float,dark:bool):
	if dark:
		bounds[key+"_dark"]=bounds[key]
		key+="_dark"
	_place(key,p,angle,factor,true)

func _build_centre():
	preload("res://scenes/valley/heritage.gd").new().build(self)
	for p in [Vector2(-19,-11),Vector2(-44,-10),Vector2(-69,-10),Vector2(-91,-11),Vector2(-104,-12),Vector2(7,11),Vector2(34,12),Vector2(44,14),Vector2(-51,12),Vector2(-89,13),Vector2(-30,119),Vector2(-12,117),Vector2(-7,110),Vector2(-8,93),Vector2(62,-15),Vector2(24,-20)]:
		_tree(p,rng.randf_range(7.,13.))
	for q in [Vector2(-43,-9),Vector2(-62,10),Vector2(24,-10),Vector2(65,-10),Vector2(-13,116)]:
		_bench(q)
	# The Milash forecourt has two clear drives and a delivery spur behind.
	_stroke(Vector2(60,-10),Vector2(60,-30),2.16)
	_stroke(Vector2(60,-30),Vector2(45,-30),2.16)
	for i in 7:
		var q=Vector2(34.85+i*3.23,-12)
		_box(_point(q,.004),Vector3(.083,.012,3.16),"84867f")
		_drift(q+Vector2(1.4,-4.65),2.95,.36,1.24)
	for i in 6:
		_drift(Vector2(25,-8-i*3.4),3.7,1.08,5.)
	for hand in [-1,1]:
		_fence(Vector2(-36,104+hand*14),Vector2(-7,104+hand*14),"527874",1.24,true)
	_fence(Vector2(-7,90),Vector2(-7,96.3),"527874",1.3,false)
	_fence(Vector2(-7,102),Vector2(-7,118),"527874",1.3,false)
	_place("barn",Vector2(-32,99),-PI*.5,1.34,true)
	_place("logs",Vector2(-30,113),0.,1.)
	_place("well",Vector2(-12,113),-.32,.91)
	_stroke(Vector2(-8,99),Vector2(-14,107),1.2,false)
	for p in [Vector2(-10,96),Vector2(-27,93),Vector2(-35,111)]: _drift(p,4.6,.68,2.1)
	# Compact shelter at the stop by the east road.
	var stop=_point(Vector2(102,-8))
	for dx in [-2.4,2.4]:
		_box(stop+Vector3(dx,1.32,0),Vector3(.11,2.65,2.3),"416273")
	_box(stop+Vector3(0,1.3,-1.12),Vector3(4.85,2.62,.11),"52798d")
	_box(stop+UP*2.7,Vector3(5.4,.22,2.79),SNOW)
	_solid(stop+Vector3(0,1.3,-1.12),Vector3(4.85,2.62,.11))
	_bench(Vector2(102,-8))
	for i in range(-1,2,2):
		_fence(zirat+Vector2(-8,i*8),zirat+Vector2(7,i*8),"40484d",1.,true)
	_fence(zirat+Vector2(-8,-8),zirat+Vector2(-8,8),"40484d",1.,true)
	for j in 7: _tree(zirat+Vector2(-11,j*3-9),rng.randf_range(9.,14.))
	_stroke(Vector2(-193,-68),zirat+Vector2(7,0),1.34,false)
	for sign_z in [-1,1]:
		_solid(_point(zirat+Vector2(6.7,sign_z*4.4),.46),Vector3(.18,.93,6.35))
	# Warm, restrained street lighting. Only the nearest lamps use real lights.
	for q in [Vector2(43,-15),Vector2(-11,101),Vector2(-33,-13),Vector2(-53,-12),Vector2(-76,-11)]:
		lamp_positions.append(_point(q,3.15))
	for i in 9:
		var bulb=OmniLight3D.new()
		bulb.light_color=Color("ffb762")
		bulb.omni_range=11.2
		bulb.omni_attenuation=1.24
		bulb.light_energy=7.1
		bulb.shadow_enabled=false
		bulb.visible=false
		add_child(bulb)
		lights.append(bulb)

func _bench(p:Vector2):
	for i in [-1,0,1]:
		_box(_point(p,.51)+Vector3(0,0,.165*i),Vector3(2.28,.074,.144),"91634b")
		_box(_point(p,.58)+Vector3(0,0,.165*i),Vector3(2.28,.065,.15),SNOW)
		_box(_point(p,.87+i*.122)+Vector3(0,0,-.23),Vector3(2.28,.105,.07),"855534")
	for dx in [-.9,.9]: _box(_point(p,.45)+Vector3(dx,0,-.14),Vector3(.09,.96,.2),"464645")
	_solid(_point(p,.32),Vector3(2.29,.62,.56))

func _powerlines():
	for k in [0,1,2,3,7,10]:
		var path=roads[k]
		var last=null
		for i in range(10,int(path.get_baked_length())-2,26):
			var t=path.sample_baked(i)
			var n=(path.sample_baked(i+1)-path.sample_baked(i-1)).normalized().orthogonal()
			var p=t+n*(5.45 if k<3 else 4.65)
			if absf(p.y-_river_z(p.x))<28 or _field(p).r<.6 or _field(p).g<.3: continue
			var top=_point(p,6.1)
			var bar=Vector3(n.x,0,n.y)
			_box(top-UP*3,Vector3(.17,6.45,.17),"696564")
			_solid(top-UP*3,Vector3(.19,6.4,.19))
			_beam(top-bar*.78,top+bar*.78,.105,"443737")
			if p.y> -160 or i%3==0:
				_beam(top-UP*.5,top-bar*1.51-UP*.16,.078,"45454c")
				_box(top-bar*1.43-UP*.22,Vector3(.64,.14,.56),"42434a")
				_glow(top-bar*1.43-UP*.30,Vector3(.58,.1,.53),LAMPS)
				lamp_positions.append(top-bar*1.43-UP*.55)
			if last!=null and last.distance_to(top)<50.:
				for side in [-.57,.57]:
					var prev=last+bar*side
					for j in range(1,9):
						var u=j/8.
						var to=last.lerp(top,u)+bar*side-UP*(u*(1.-u)*2.65)
						_beam(prev,to,.026,"292326")
						prev=to
			last=top

func _woods():
	for i in 11300:
		var p=Vector2(rng.randf_range(-795,795),rng.randf_range(-775,775))
		if _field(p).r<4 or _field(p).g<2 or absf(p.y-_river_z(p.x))<14 or _lake_distance(p)<1.07: continue
		var edge=maxf(absf(p.x)*1.11,absf(p.y)*.98)+32*sin(p.x*.026)+23*cos(p.y*.029)
		if edge<405 and p.y> -407: continue
		if absf(p.x-70)<8 and absf(p.y-RAVINE)<36: continue
		_tree(p,rng.randf_range(8.,22.),true)
	for spec in [[Vector2(62,-31),Vector2(24,-32)],[Vector2(-93,-32),Vector2(-16,-32)],[Vector2(-100,-6),Vector2(-22,-7)],[Vector2(9,53),Vector2(12,9)],[Vector2(-85,36),Vector2(-14,38)],[Vector2(-135,-68),Vector2(-110,-67)],[Vector2(-144,-58),Vector2(-143,-42)]]:
		for i in 8:
			var p=spec[0].lerp(spec[1],(i+.42)/8.)+Vector2(rng.randf_range(-1.,1.),rng.randf_range(-1.,1.))
			if _field(p).r<2. or _field(p).g<1.05: continue
			if p.distance_to(market)<9. or p.distance_to(Vector2(19,-22))<6.: continue
			_tree(p,rng.randf_range(6.2,12.7))
	for i in 950:
		var p=Vector2(rng.randf_range(-352,352),rng.randf_range(-390,355))
		if _field(p).r<4 or _field(p).g<1.6 or absf(p.y-_river_z(p.x))<14 or _lake_distance(p)<1.1: continue
		if absf(p.x)<150 and absf(p.y)<97: continue
		if not _vacant(p,1.4): continue
		if absf(p.y-_river_z(p.x))<38 or _lake_distance(p)<1.34 or i%4==0:
			_tree(p,rng.randf_range(6.,14.),i%3!=0)

# Half-metre light atlas shared by every terrain tile. Red stores window
# spill, green stores contact shade. No additional lights or per-frame work.
func _yard_light():
	var atlas=Image.create(1280,1536,false,Image.FORMAT_RG8)
	for i in lots.size():
		var lot=lots[i]
		var f:Vector2=lot.front
		var side=f.orthogonal()
		var centre:Vector2=lot.p-side*(1.93 if i%5 in [0,2] else 1.56)
		var lit=i%5==0 if lot.far else i%7!=6
		var pixel=Vector2i((centre+Vector2(320,448))*2.)
		for y in range(pixel.y-23,pixel.y+24):
			for x in range(pixel.x-23,pixel.x+24):
				var delta=Vector2(x,y)*.5-Vector2(320,448)-centre
				var along=delta.dot(f)
				var across=absf(delta.dot(side))
				var shade=1.-smoothstep(-.4,1.9,maxf(across-3.6,absf(along)-3.4))
				var warm=0.
				if lit and along>2. and along<10.:
					var reach=(along-2.)/8.
					var beam=absf(across-1.85)
					var spread=.58+reach*1.25
					var frame=smoothstep(.04,.19+reach*.51,beam)
					warm=(1.-smoothstep(.2,1.,beam/spread))*(.44+.56*frame)
					warm*=smoothstep(2.,3.7,along)*(1.-smoothstep(3.9,10.,along))
				if shade+warm>0. and x>=0 and x<1280 and y>=0 and y<1536:
					atlas.set_pixel(x,y,Color(warm,shade,0.))
	atlas.generate_mipmaps()
	return ImageTexture.create_from_image(atlas)

func _landscape():
	land_shader=ShaderMaterial.new()
	land_shader.shader=load(LOCAL+"powder.gdshader")
	land_shader.set_shader_parameter("simple",low)
	land_shader.set_shader_parameter("yard_light",_yard_light())
	land_shader.set_shader_parameter("evening",night)
	land_shader.set_shader_parameter("field",ImageTexture.create_from_image(mask))
	land_shader.set_shader_parameter("grit",load(PAINT+"snow_micro_response.png"))
	land_shader.set_shader_parameter("fresh",load(PAINT+"snow_fresh_v2_albedo.png"))
	land_shader.set_shader_parameter("pack",load(PAINT+"snow_road_v1_albedo.png"))
	land_shader.set_shader_parameter("detail",load(PAINT+"snow_micro_normal.png"))
	# Separate frustum-cullable tiles share seam normals and an index pattern.
	var indices=PackedInt32Array()
	for z in 50:
		for x in 50:
			var i=z*51+x
			indices.append_array(PackedInt32Array([i,i+1,i+51,i+1,i+52,i+51]))
	for tz in 16:
		for tx in 16:
			var verts=PackedVector3Array()
			var normals=PackedVector3Array()
			verts.resize(51*51)
			normals.resize(51*51)
			for dz in 51:
				for dx in 51:
					var z=tz*50+dz
					var x=tx*50+dx
					var i=z*GRID+x
					var k=dz*51+dx
					verts[k]=Vector3(x*2-EXTENT,heights[i],z*2-EXTENT)
					var hx=heights[maxi(i-1,0)]-heights[mini(i+1,heights.size()-1)]
					var hz=heights[maxi(i-GRID,0)]-heights[mini(i+GRID,heights.size()-1)]
					normals[k]=Vector3(hx,4,hz).normalized()
			var arr=[]
			arr.resize(Mesh.ARRAY_MAX)
			arr[Mesh.ARRAY_VERTEX]=verts
			arr[Mesh.ARRAY_NORMAL]=normals
			arr[Mesh.ARRAY_INDEX]=indices
			var land=MeshInstance3D.new()
			land.mesh=ArrayMesh.new()
			land.mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,arr)
			land.material_override=land_shader
			land.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
			add_child(land)
	var collision=CollisionShape3D.new()
	var shape=HeightMapShape3D.new()
	shape.map_width=GRID
	shape.map_depth=GRID
	var h=heights.duplicate()
	for i in h.size(): h[i]*=.5
	shape.map_data=h
	collision.name="WinterHeightField"
	collision.shape=shape
	collision.scale=Vector3.ONE*2
	terrain_body.add_child(collision)

func _channels():
	var mat=ShaderMaterial.new()
	mat.shader=load(LOCAL+"rapids.gdshader")
	for segment in 16:
		var surf=SurfaceTool.new()
		surf.begin(Mesh.PRIMITIVE_TRIANGLES)
		surf.set_material(mat)
		for j in 101:
			var x=segment*100-800+j
			var z=_river_z(x)
			for s in 25:
				var p=Vector2(x,z+s-12)
				var wave=pow(.5+.5*sin(p.x*.312+cos(p.y*1.14)*2.1),4.)
				surf.set_color(Color(.09+.55*wave,.52,smoothstep(7.,11.,absf(s-12)),1))
				surf.set_uv(Vector2(x,s))
				surf.set_normal(UP)
				surf.add_vertex(Vector3(p.x,-.24-x*.004,p.y))
				if s==24 or j==100: continue
				var i=j*25+s
				for n in [i,i+25,i+1,i+1,i+25,i+26]: surf.add_index(n)
		var water_node=MeshInstance3D.new()
		water_node.mesh=surf.commit()
		water_node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(water_node)
	for i in 420:
		var x=rng.randf_range(-393,393)
		var p=Vector2(x,_river_z(x)+(1 if i%2 else -1)*rng.randf_range(9.,13.))
		_drift(p,rng.randf_range(1.6,4.7),.76,1.9)
	# Level crossing with reinforced low abutments, deck and rails.
	_deck(JUNCTION,4.,8.2,36.,false)
	_deck(Vector2(70,RAVINE),15.,2.1,34.,true)
	for i in 13:
		var z=36+i*3.4
		var p=Vector2(144+sin(i*.46)*5,z)
		if _lake_distance(p)>1.02: _tree(p,8.4+i%4)
	for i in 11:
		var p=Vector2(137+i*2,66)
		_box(Vector3(p.x,2.28,p.y),Vector3(2.,.18,2.4),"665444")
		_box(Vector3(p.x,2.4,p.y),Vector3(2.01,.082,2.41),SNOW)
		for d in [-1,1]: _box(Vector3(p.x,2.2,p.y+d*1.1),Vector3(.16,1.2,.16),"5e5045")
	_solid(Vector3(147,2.27,66),Vector3(22,.34,2.4))
	_stroke(Vector2(111,65),Vector2(138,66),1.5,false)

func _deck(p:Vector2,h:float,width:float,length:float,foot:bool):
	var c=Vector3(p.x,h,p.y)
	_box(c-UP*.38,Vector3(width,.68,length),"514643" if foot else "706e6b")
	_box(c-UP*.013,Vector3(width,.042,length),"b7c4d2" if foot else "8d98a4")
	_solid(c-UP*.38,Vector3(width,.76,length))
	for s in [-1,1]:
		var edge=c+Vector3((width*.5-.09)*s,0,0)
		_box(edge+UP*.86,Vector3(.15,.16,length),"6d5544" if foot else "39505e")
		_box(edge+UP*.965,Vector3(.17,.072,length),SNOW)
		_box(edge+UP*.48,Vector3(.1,.088,length),"48515a")
		_solid(edge+UP*.48,Vector3(.24,1.,length))
		for z in range(-int(length/2),int(length/2)+1,2):
			_box(edge+Vector3(0,.41,z),Vector3(.13,1.03,.15),"55453c" if foot else "526271")
		if foot:
			for z in range(-16,17):
				var t=z/16.
				var a=edge+Vector3(0,1.4+t*t*1.66,z)
				var b=edge+Vector3(0,1.4+(t+.0625)*(t+.0625)*1.66,z+1)
				if z<16: _beam(a,b,.054,"393537")
				_box(edge+Vector3(0,a.y-h, z)-UP*(a.y-h-.82)*.5,Vector3(.045,a.y-h-.82,.045),"443838")
		else:
			_box(c+Vector3(0,-3,s*10),Vector3(6,5.45,1.4),"797875")

func _barriers():
	for loc in [Vector2(72,-134),Vector2(70,-439),Vector2(46,PASS_Z)]:
		if loc.y==PASS_Z: _solid(_point(loc,.85),Vector3(7.7,1.7,.17))
		var parent=river_gate if loc.y== -134 else (woods_gate if loc.y== -439 else self)
		var base=_point(loc)
		var width=7.6 if parent!=woods_gate else 3.
		for i in 16:
			var bar=MeshInstance3D.new()
			bar.mesh=BoxMesh.new()
			bar.mesh.size=Vector3(width/16.,.24,.14)
			var color=StandardMaterial3D.new()
			color.albedo_color=Color("b03928" if i%2 else "ede7d7")
			bar.material_override=color
			bar.position=base+Vector3((i-7.5)*width/16.,.94,0)
			parent.add_child(bar)
		for side in [-1,1]:
			var q=base+Vector3(side*(width*.5+.15),0,0)
			_box(q+UP*.67,Vector3(.24,1.34,.24),"474348")
			_glow(q+UP*1.42,Vector3(.16,.18,.16),"ff8632")

func _air():
	air_node=preload("res://scenes/valley/winter_air.gd").new()
	add_child(air_node)
	air_node.setup(self)
	var residents=preload("res://scenes/valley/winter_residents.gd").new()
	add_child(residents)
	residents.setup(self)

func _load_public():
	var count=0
	for key in landmarks:
		var spec=landmarks[key]
		var file="res://.godot/valley-"+key+".scn"
		if not FileAccess.file_exists(file):
			push_warning("Bake missing "+key)
			if key=="mosque": _centre(spec[0],true)
			elif key=="school": _centre(spec[0],false)
			elif key=="fap": _place("clinic",spec[0],spec[1],1.,true)
			elif key=="babai": _place("hero",home,spec[1],1.,true)
			continue
		var loaded=load(file)
		if loaded==null: continue
		var building=loaded.instantiate()
		building.position=_point(spec[0],.06 if key!="zirat" else 0.)
		building.rotation.y=spec[1]
		if key=="zirat":
			# The original gate and the two companion stones had a separate placement override.
			for part in building.get_children():
				if part is Node3D and part.position.z>11.: part.position+=Vector3(3.,0.,-15.76)
		add_child(building)
		count+=1
		for child in building.get_children():
			if not child is GeometryInstance3D: continue
			var size=child.get_aabb().get_longest_axis_size()
			var old_range=child.visibility_range_end
			var far=old_range
			if (old_range==0 or old_range>150) and size<5.: far=93.
			if key=="mosque" and child.get_aabb().size.y>3.: far=465.
			if key in ["milash","babai","school","club","office","mosque"] and size<2.8:
				far=minf(far,38.)
			var near=far*.57 if far<175 else far*.64
			child.visibility_range_end=near if low else far
			visibility.append([child,far,near])
			if size<2.8: child.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
			var material=child.material_override
			if material is ShaderMaterial and "float deposit = putty" in material.shader.code:
				var glass=StandardMaterial3D.new()
				glass.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA
				glass.roughness=.51
				glass.albedo_color=Color("2d444d8b")
				child.material_override=glass
	print("winter-landmarks ",count," / ",landmarks.size())

func _vehicles():
	for part in car.get_children():
		if not part is MeshInstance3D: continue
		for i in part.mesh.get_surface_count():
			var glass=part.get_surface_override_material(i)
			if not glass is StandardMaterial3D or glass.transparency==BaseMaterial3D.TRANSPARENCY_DISABLED: continue
			glass.roughness=.37
			glass.metallic_specular=.22
	var tail_mat=StandardMaterial3D.new()
	tail_mat.emission_enabled=true
	tail_mat.emission=Color("f6210b")
	tail_mat.emission_energy_multiplier=1.75
	tail_mat.albedo_color=Color("af2612")
	for side in [-1,1]:
		var stop_lamp=MeshInstance3D.new()
		stop_lamp.mesh=BoxMesh.new()
		stop_lamp.mesh.size=Vector3(.152,.065,.028)
		stop_lamp.position=Vector3(side*.63,.669,1.91)
		stop_lamp.mesh.material=tail_mat
		car.add_child(stop_lamp)
	for dx in [-.58,.58]:
		var light=SpotLight3D.new()
		light.position=Vector3(dx,.86,-2.16)
		light.rotation.x=-.089
		light.light_color=Color("ffe1ad")
		light.light_energy=7.6
		light.spot_range=28
		light.spot_angle=31
		light.spot_angle_attenuation=1.5
		car.add_child(light)
		beams.append(light)
	for data in [[Vector2(-10,25),0.,"64727e"],[Vector2(127,-316),1.52,"54675e"]]:
		var copy=car.duplicate()
		copy.position=_point(data[0],-.026)
		copy.rotation.y=data[1]
		for child in copy.get_children():
			if child is Light3D: child.visible=false
			if child is MeshInstance3D:
				for i in child.mesh.get_surface_count():
					if child.mesh.surface_get_material(i)!=null and child.mesh.surface_get_material(i).resource_name=="NivaEnamel":
						var mat=child.get_surface_override_material(i).duplicate()
						mat.albedo_color=Color(data[2])
						child.set_surface_override_material(i,mat)
				child.visibility_range_end=68. if low else 109.
				child.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(copy)
		_solid(copy.position+UP*.84,Vector3(1.83,1.63,3.98),copy.basis)
	var cop=load("res://assets/third_party/police/vaz2106_static.glb").instantiate()
	cop.position=_point(Vector2(82,-227),-.035)
	add_child(cop)
	for x in [-.73,.73]:
		for z in [-1.23,1.21]:
			var wheel=car.find_child("NivaWheel",true,false)
			if wheel!=null:
				var copy=wheel.duplicate()
				copy.position=Vector3(x,.335,z)
				cop.add_child(copy)
	_solid(cop.position+UP*.78,Vector3(1.7,1.54,4.27))
	tyre_pool=MultiMeshInstance3D.new()
	var strip=PlaneMesh.new()
	strip.size=Vector2(.205,.64)
	var road_mat=StandardMaterial3D.new()
	road_mat.albedo_color=Color("66748866")
	road_mat.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA
	strip.material=road_mat
	var mm=MultiMesh.new()
	mm.transform_format=MultiMesh.TRANSFORM_3D
	mm.mesh=strip
	mm.instance_count=320
	mm.visible_instance_count=0
	tyre_pool.multimesh=mm
	tyre_pool.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(tyre_pool)

func _stamp():
	if driver.position.distance_squared_to(last_stamp)<.28: return
	last_stamp=driver.position
	if absf(driver.position.z-_river_z(driver.position.x))<20: return
	for dx in [-.78,.78]:
		var p=driver.to_global(Vector3(dx,0,1.1))
		var q=Vector2(p.x,p.z)
		var rot=Basis(Quaternion(UP,driver.get_floor_normal()))*driver.basis
		tyre_pool.multimesh.set_instance_transform(tyre_cursor%320,Transform3D(rot,_point(q,.035)))
		tyre_cursor+=1
	tyre_pool.multimesh.visible_instance_count=mini(tyre_cursor,320)

func _can_exit(q:Vector3):
	var p=Vector2(q.x,q.z)
	if not _safe(p): return false
	var check=PhysicsShapeQueryParameters3D.new()
	check.shape=driver.get_child(0).shape
	check.transform=Transform3D(Basis.IDENTITY, Vector3(q.x,maxf(q.y,_at(p))+1.01,q.z))
	check.exclude=[driver.get_rid()]
	check.collision_mask=1
	return get_world_3d().direct_space_state.intersect_shape(check,1).is_empty()

func _select(next:int,reset=false):
	if next==2: return
	if next==0:
		if reset or driver.position==Vector3.ZERO:
			driver.position=_point(ENTRY,.11)
			heading=0.
		elif parked!=null:
			driver.position=parked.position+UP*.11
			heading=parked.rotation.y
		var body=BoxShape3D.new()
		body.size=Vector3(1.81,1.47,3.97)
		driver.get_child(0).shape=body
		driver.get_child(0).position.y=.79
		if parked!=null:
			parked.position=Vector3(0,-90,0)
			parked.queue_free()
			parked=null
		car.visible=true
		driver.floor_snap_length=.54
	else:
		if mode==1: return
		if absf(speed)>1.5:
			_say("Сначала останови машину")
			return
		var at=driver.position
		parked=car.duplicate()
		parked.transform=driver.transform*car.transform
		add_child(parked)
		for bulb in parked.get_children():
			if bulb is Light3D: bulb.visible=false
		var barrier=StaticBody3D.new()
		var hit=CollisionShape3D.new()
		hit.shape=driver.get_child(0).shape
		hit.position.y=.79
		barrier.add_child(hit)
		parked.add_child(barrier)
		car.visible=false
		var capsule=CapsuleShape3D.new()
		capsule.radius=.25
		capsule.height=1.74
		driver.get_child(0).shape=capsule
		driver.get_child(0).position.y=.88
		driver.floor_snap_length=.39
		var q=at-driver.basis.x*1.52
		barrier.collision_layer=0
		if ready_for_input and not _can_exit(q): q=at+driver.basis.x*1.52
		if ready_for_input and not _can_exit(q):
			parked.queue_free()
			parked=null
			car.visible=true
			_select(0)
			_say("Слишком тесно, остановись на свободном месте")
			return
		barrier.collision_layer=1
		driver.position=Vector3(q.x,maxf(at.y,_at(Vector2(q.x,q.z)))+.14,q.z)
	heading=wrapf(heading,-PI,PI)
	driver.rotation.y=heading
	driver.velocity=Vector3.ZERO
	yaw=heading
	pitch=-.073 if next==0 else -.022
	speed=0.
	skidding=0.
	mode=next
	_view()

func _say(message:String):
	status_text=message
	tip_time=4.2
	notice.text=message

func _interface():
	hint.text="WASD   движение       E   действие       1 / 2   Нива и пешком       M   радио       L   свет       Tab   карта       H   скрыть"
	hint.position=Vector2(50,1014)
	hint.modulate=Color("eae8dfd8")
	hint.add_theme_font_size_override("font_size",23)
	camera.fov=57.0
	var layer=hint.get_parent()
	layer.add_child(notice)
	notice.position=Vector2(50,48)
	notice.add_theme_font_size_override("font_size",27)
	notice.add_theme_constant_override("outline_size",7)
	notice.add_theme_color_override("font_outline_color",Color("171e2bcb"))
	overview=preload("res://scenes/valley/guide.gd").new()
	overview.world=self
	layer.add_child(overview)
	overview.hide()
	_vignette()
	_say("Кара-Урман   /   Декабрь     •     У магазина «Миләш»")

func _goal():
	match delivery:
		0: return [Vector2(45,-15),"«Миләш»  ·  Забрать термос для дорожников"]
		1: return [Vector2(72,-128),"Мост  ·  Передать термос бригаде"]
		2: return [Vector2(146,-330),"Лесничество  ·  Забрать настил у крыльца"]
		3: return [Vector2(70,-435),"Овраг  ·  Закончить настил моста пешком"]
	return [home,"Дом бабая  ·  Путь в лес открыт"]

func _task_distance():
	var goal=_goal()
	return Vector2(driver.position.x,driver.position.z).distance_to(goal[0])

func _interact():
	if delivery<4 and _task_distance()<9.:
		if delivery==3 and mode==0:
			_say("У края оврага оставь Ниву и выйди на 2")
			return
		if absf(speed)>1.5:
			_say("Остановись, чтобы помочь")
			return
		delivery+=1
		match delivery:
			1: _say("Термос взял. Бригада у моста за магазином")
			2:
				level=BANK
				river_gate.visible=false
				_say("Бригада открыла проезд. В лесничество через Заречье")
			3: _say("Доски в машине. Дальше к оврагу за лесничеством")
			4:
				level=FOREST
				woods_gate.visible=false
				_say("Мост готов. Дальше в Кара-Урман можно только пешком")
	elif mode==1 and parked!=null and driver.position.distance_to(parked.position)<4.:
		_select(0)
	else: _say(_goal()[1]+"    "+str(roundi(_task_distance()))+" м")

func _input(ev):
	if not ready_for_input: return
	if campaign: return
	if ev is InputEventKey and ev.pressed and not ev.echo:
		match ev.physical_keycode:
			KEY_TAB:
				map_open=not map_open
				overview.visible=map_open
				overview.queue_redraw()
				Input.mouse_mode=Input.MOUSE_MODE_VISIBLE if map_open else Input.MOUSE_MODE_CAPTURED
				return
			KEY_ESCAPE:
				if map_open:
					map_open=false
					overview.hide()
					Input.mouse_mode=Input.MOUSE_MODE_CAPTURED
					return
			KEY_H:
				notice.visible=not hint.visible
			KEY_R: _select(0,true); return
			KEY_1:
				if mode==0: return
			KEY_E:
				if not map_open: _interact()
			KEY_L:
				night=not night
				_time_of_day()
			KEY_F:
				for light in beams: light.visible=not light.visible
			KEY_F4:
				low=not low
				_quality()
				_say("Экономный режим" if low else "Полная детализация")
			KEY_3: return
	if not map_open: super._input(ev)

func pass_limit(): return PASS_Z+7.

func _drivable(p:Vector2):
	return _allowed(p,true)

func _safe(p:Vector2):
	return _allowed(p,mode==0)

func _walkable(p:Vector2):
	return _allowed(p,false)

func _allowed(p:Vector2,driving:bool):
	if p.y>PASS_Z+7. or p.y< -648 or absf(p.x)>568: return false
	var dz=p.y-_river_z(p.x)
	if absf(dz)<14 and (level==START or absf(p.x-BRIDGE)>3.77): return false
	if level==START and dz<(27.95 if driving else 26.35) and absf(p.x-BRIDGE)<5.: return false
	var gap=p.y-_ravine_z(p.x)
	if (level<FOREST or driving) and gap<21.3 and absf(p.x-70)<4.: return false
	if absf(gap)<15.8 and (level<FOREST or driving or absf(p.x-70)>.91): return false
	return true

func _budget(dt):
	# Only reduce internal 3D resolution for sustained overruns. No changes
	# to input, native UI resolution, physics or terrain detail.
	if map_open or dt>.1 or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	frame_window+=dt
	frame_count+=1
	if frame_window<2.5: return
	var fps=frame_count/frame_window
	frame_count=0
	frame_window=0.
	var old=render_step
	if fps<52.: render_step=mini(render_step+1,2)
	elif fps>59.4: render_step=maxi(render_step-1,0)
	if render_step!=old:
		get_viewport().scaling_3d_scale=(.76-.055*render_step) if low else (1.-.08*render_step)

func district_anchor(key:String):
	var spec=landmarks[key]
	return global_transform*Transform3D(Basis(UP,spec[1]),_point(spec[0],.06 if key!="zirat" else 0.))

func set_delivery(stage:int):
	delivery=stage
	level=FOREST if stage>=4 else (BANK if stage>=2 else START)
	river_gate.visible=level<1
	woods_gate.visible=level<2

func _player_position():
	return to_local(driver.global_position) if campaign else driver.position

func _process(dt):
	if campaign and ready_for_input:
		camera=get_viewport().get_camera_3d()
	if not ready_for_input or not is_instance_valid(camera) or not camera.is_inside_tree(): return
	if not campaign: _budget(dt)
	var eye=to_local(camera.global_position)
	var vp=_player_position() if mode==0 or parked==null else parked.position
	var by=heading if mode==0 or parked==null else parked.rotation.y
	if campaign:
		heading=camera.global_rotation.y
		vp=to_local(live_car.global_position) if is_instance_valid(live_car) else Vector3(900,0,900)
		if is_instance_valid(live_car): by=live_car.global_rotation.y
	land_shader.set_shader_parameter("vehicle",Vector4(vp.x,vp.z,cos(by),sin(by)))
	light_timer-=dt
	hud_timer-=dt
	tip_time-=dt
	if light_timer<0:
		light_timer=.34
		var nearest=[]
		for p in lamp_positions:
			var d=p.distance_squared_to(eye)
			if d<42.*42.: nearest.append([d,p])
		nearest.sort_custom(func(a,b):return a[0]<b[0])
		for i in lights.size():
			var enable=i<nearest.size() and (not low or i<5)
			lights[i].visible=enable
			if enable:
				lights[i].position=nearest[i][1]
				var height=lights[i].position.y-_at(Vector2(lights[i].position.x,lights[i].position.z))
				lights[i].light_energy=(7.85 if height>4 else 3.35) * (1.-smoothstep(24.,42.,sqrt(nearest[i][0])))
				lights[i].omni_range=12. if height>4 else 6.7
	if campaign: return
	if hud_timer<=0. and tip_time<=0:
		hud_timer=.16
		var goal=_goal()
		var dist=_task_distance()
		var p=Vector2(driver.position.x,driver.position.z)
		var dir=goal[0]-p
		var angle=wrapf(atan2(dir.x,-dir.y)+yaw,-PI,PI)
		var pointer="↑" if absf(angle)<.28 else ("↓" if absf(angle)>2.78 else ("→" if angle>0 else "←"))
		notice.text=("E    " if dist<9. and delivery<4 else pointer+"    ")+goal[1]+"    "+str(roundi(dist))+" м"
		if p.y>PASS_Z-18.: notice.text="Перевал замело. Дорогу в район ещё не расчистили"
		if level==START and p.distance_to(JUNCTION)<40 and delivery==0: notice.text="Переправа закрыта. В «Миләш» ждёт термос для бригады"
		if mode==0 and p.y< -421: notice.text="Дальше пешком   ·   2"

func _physics_process(dt):
	if campaign or not ready_for_input or map_open or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	var axes=Input.get_vector("move_left","move_right","move_forward","move_backward")
	var q=Vector2(driver.position.x,driver.position.z)
	var velocity=Vector3.ZERO
	if mode==0:
		var off=smoothstep(.35,3.8,_field(q).r)
		var throttle=Input.get_axis("move_backward","move_forward")
		var brake=Input.is_physical_key_pressed(KEY_SPACE)
		var target=0. if brake else throttle*(lerpf(19.5,12.,off) if throttle>0 else 6.)
		var gain=13. if brake else (7. if speed*target<0 else (3.4 if target==0 else 5.2))
		speed=move_toward(speed,target,dt*gain)
		var slide=.17 if brake and speed>3. else 0.
		var turn=-axes.x*clampf(speed*.3,-1,1)*(1.12+slide)*dt
		heading+=turn
		yaw+=turn
		if absf(speed)>1: yaw=lerp_angle(yaw,heading,dt*3.1)
		skidding=move_toward(skidding,axes.x*speed*absf(speed)*(.004+slide*.018),dt*5.2)
		velocity=Vector3(-skidding,0,-speed).rotated(UP,heading)
		for wheel in wheels: wheel.rotate_x(-speed*dt/.345)
	else:
		heading=yaw
		velocity=Vector3(axes.x,0,axes.y).rotated(UP,yaw)*(6.6 if Input.is_physical_key_pressed(KEY_SHIFT) else 3.2)
	driver.rotation.y=heading
	var dest=driver.position+velocity*dt
	if not _safe(Vector2(dest.x,dest.z)):
		velocity=Vector3.ZERO
		speed=0
		skidding=0
	velocity.y=minf(driver.velocity.y,0)-dt*22
	driver.velocity=velocity
	driver.move_and_slide()
	if mode==0 and driver.is_on_floor():
		var n=driver.basis.inverse()*driver.get_floor_normal()
		car.basis=car.basis.slerp(Basis(Quaternion(UP,n)),minf(dt*12,1.))
		if driver.is_on_wall() and driver.get_real_velocity().length()<absf(speed)*.25: speed=move_toward(speed,0.,dt*26.)
		if absf(speed)>1 and not low: _stamp()
	_view()

func _view():
	camera.rotation=Vector3(pitch,yaw,0)
	if mode==1:
		camera.position=driver.position+UP*1.62
		return
	var origin=driver.position+UP*1.4
	var dest=origin+camera.basis.z*6.66+UP*.46+camera.basis.x*.49
	var query=PhysicsRayQueryParameters3D.create(origin,dest,1,[driver.get_rid()])
	var hit=get_world_3d().direct_space_state.intersect_ray(query)
	camera.position=dest if hit.is_empty() else hit.position+hit.normal*.23

func _arrival():
	# Start on foot, with a clear view of the destination and an unobstructed
	# exit towards the high street. R still provides the second start at home.
	driver.position=_point(Vector2(36.42,-11.6),-.018)
	driver.rotation.y=2.86
	heading=2.86
	_select(1)
	driver.position=_point(Vector2(38.85,-3.3),.065)
	yaw=-.381
	pitch=.022
	_view()

func _vignette():
	var layer=CanvasLayer.new()
	layer.layer=0
	add_child(layer)
	var quad=ColorRect.new()
	quad.mouse_filter=Control.MOUSE_FILTER_IGNORE
	quad.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var mat=ShaderMaterial.new()
	mat.shader=Shader.new()
	mat.shader.code="""
shader_type canvas_item;
void fragment(){
	vec2 d=UV-.5;
	float edge=smoothstep(.072,.55,dot(d,d));
	COLOR=vec4(.012,.017,.041,.29*edge);
}
"""
	quad.material=mat
	layer.add_child(quad)
