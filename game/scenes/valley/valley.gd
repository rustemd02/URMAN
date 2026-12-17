extends Node3D
## Standalone layout study. No campaign, save, object IDs or legacy height data.
const HALF = 336
const SIDE = HALF * 2 + 1
const PAINT = "res://assets/textures/painterly/"
const MODELS = "res://assets/models/"
const LOCAL = "res://scenes/valley/"
const UP = Vector3.UP
const POND = Vector2(102, 43)
const WATER = -2.05
const COLORS = ["708b83","7c4238","9b8763","3d6c6d","71818c","56714c","806245"]
var rng = RandomNumberGenerator.new()
const District = preload("district.gd")
const Houses = preload("summer_houses.gd")
var ring:Curve3D
var foundation = 0.0
var atlas=Control.new()
var trip = Label.new()
var roads = []
var lots = []
var heights = PackedFloat32Array()
# Signed distance to pavement and yard paths in metres. The same field controls
# shoulders, driveways, summer grass and planting setbacks at every junction.
var mask = Image.create(SIDE*2-1,SIDE*2-1,false,Image.FORMAT_RGF)
var pieces = {}
var batches = {}
var bounds = {}
var terrain_body = StaticBody3D.new()
var camera = Camera3D.new()
var driver = CharacterBody3D.new()
var car = Node3D.new()
var wheels = []
var speed = 0.0
var heading = .16
var pitch = -.055
var yaw = 0.0
var mode = 0
var sky_env_override
var hint = Label.new()
var unit = BoxMesh.new()
var pier_start = Vector2.ZERO
var pier_end = Vector2.ZERO

func _ready():
	rng.seed = 190817
	add_child(terrain_body)
	_daylight()
	_network()
	_grade()
	_models()
	_settle()
	_pond_walk()
	_summer()
	_landscape()
	ring = District.build(self)
	_countryside()
	_publish()
	_controls()
	print("Valley | lots=",lots.size()," roads=",roads.size()," loaded_ms=",Time.get_ticks_msec())

func _daylight(install=true):
	var sun = DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-21,-64,0)
	sun.light_energy = 2.45
	sun.light_color = Color("ffe1b5")
	sun.shadow_enabled = true
	sun.directional_shadow_max_distance = 145
	sun.shadow_normal_bias = 1.15
	sun.shadow_blur = 1.35
	add_child(sun)
	var env = Environment.new()
	var sky_mat = ShaderMaterial.new()
	sky_mat.shader = load("res://assets/materials/act1/winter_sky.gdshader")
	var sky_params = {"clouds":load(PAINT+"winter_clouds_v1.png"),"sky_top":Color("31679e"),
		"sky_horizon":Color("fcdfb7"),"ground_horizon":Color("d4cbb3"),"ground_bottom":Color("575e55"),
		"cloud_tint":Color("fff7ecdc"),"key_color":sun.light_color,"key_direction":sun.basis.z,
		"sun_curve":.24,"sun_angle":.055,"key_energy":1.9,"season_clouds":1}
	for key in sky_params:
		sky_mat.set_shader_parameter(key,sky_params[key])
	env.sky = Sky.new()
	env.sky.sky_material = sky_mat
	env.background_mode = Environment.BG_SKY
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("c2d5ed")
	env.ambient_light_energy = .42
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	env.tonemap_exposure = 1.04
	env.adjustment_enabled=true
	env.adjustment_contrast=1.09
	env.adjustment_saturation=1.14
	env.tonemap_white = 4
	env.fog_enabled = true
	env.fog_light_color = Color("b6ced7")
	env.fog_density = .00043
	env.fog_sky_affect = .16
	env.fog_sun_scatter = .24
	env.ssao_enabled = true
	env.ssao_radius = 1.35
	env.ssao_intensity = 2.0
	var sky_node = WorldEnvironment.new()
	sky_node.environment = env
	if not install:
		sky_env_override=env
		sky_node.free()
		return
	add_child(sky_node)
	get_viewport().screen_space_aa = Viewport.SCREEN_SPACE_AA_FXAA

func _stroke(a:Vector2,b:Vector2,r:float,asphalt=true):
	var ab = b-a
	var l = maxf(.001,ab.length_squared())
	var lo = ((a.min(b)-Vector2.ONE*(r+3))+Vector2.ONE*HALF)*2
	var hi = ((a.max(b)+Vector2.ONE*(r+3))+Vector2.ONE*HALF)*2
	for z in range(maxi(0,floori(lo.y)),mini(SIDE*2-1,ceili(hi.y))):
		for x in range(maxi(0,floori(lo.x)),mini(SIDE*2-1,ceili(hi.x))):
			var q = Vector2(x*.5-HALF,z*.5-HALF)-a
			var d = (q-ab*clampf(q.dot(ab)/l,0,1)).length()-r
			var c = mask.get_pixel(x,z)
			if asphalt: c.r = minf(c.r,d)
			else: c.g = minf(c.g,d)
			mask.set_pixel(x,z,c)

func _field(p:Vector2):
	return mask.get_pixel(clampi(roundi((p.x+HALF)*2),0,SIDE*2-2),clampi(roundi((p.y+HALF)*2),0,SIDE*2-2))

func _road(width:float,coords:Array):
	var path = Curve2D.new()
	path.bake_interval = 1.7
	for i in coords.size():
		var a = coords[maxi(i-1,0)]
		var b = coords[mini(i+1,coords.size()-1)]
		var t = (b-a)*.155
		path.add_point(coords[i],-t,t)
	var length = path.get_baked_length()
	var prev = coords[0]
	for k in range(4,ceili(length)+4,4):
		var next = path.sample_baked(minf(k,length),true)
		_stroke(prev,next,width*.5)
		prev = next
	roads.append(path)

func _network():
	mask.fill(Color(10,10,0))
	# North road, west ridge loop, mill pond loop and short connectors.
	_road(7.2,[Vector2(-94,336),Vector2(-55,233),Vector2(-50,157),Vector2(-20,94),Vector2(-26,46),Vector2(-14,0),Vector2(-26,-65),Vector2(7,-143),Vector2(66,-205),Vector2(125,-340)])
	_road(5.8,[Vector2(-50,157),Vector2(-108,136),Vector2(-161,83),Vector2(-152,18),Vector2(-180,-43),Vector2(-166,-99),Vector2(-107,-140),Vector2(-38,-128),Vector2(7,-143)])
	_road(5.5,[Vector2(-20,94),Vector2(45,126),Vector2(121,134),Vector2(195,84),Vector2(190,13),Vector2(162,-48),Vector2(97,-72),Vector2(45,-51),Vector2(-26,-65)])
	_road(5.7,[Vector2(-152,18),Vector2(-95,3),Vector2(-57,6),Vector2(-14,0),Vector2(24,7),Vector2(45,-51)])
	_road(4.6,[Vector2(-108,136),Vector2(-90,76),Vector2(-95,3),Vector2(-118,-62),Vector2(-107,-140)])
	_road(4.7,[Vector2(-180,-43),Vector2(-118,-62),Vector2(-73,-73),Vector2(-26,-65)])
	_road(4.9,[Vector2(24,7),Vector2(26,51),Vector2(45,126)])
	_road(5.0,[Vector2(97,-72),Vector2(105,-122),Vector2(66,-205)])
	_road(4.4,[Vector2(-161,83),Vector2(-227,82),Vector2(-269,58),Vector2(-336,70)])
	_stroke(Vector2(-18,-5),Vector2(5,-5),7.2)
	_stroke(Vector2(-13,6),Vector2(7,6),5.5)
	var total = 0.0
	for path in roads: total += path.get_baked_length()
	print("Asphalt: ",roundi(total)," m")

func _natural(p:Vector2):
	var x = p.x
	var z = p.y
	var hills = 5.4*sin(.022*x+.007*z) + 3.8*cos(.029*z-.006*x)
	var outer = smoothstep(154,311,p.length())
	var rim = outer*(22+12*sin(.036*x)*cos(.023*z)+8*sin(.033*z+.014*x))
	var rise = 3.6-.024*x + hills*.51 + 9.5*exp(-((p-Vector2(-140,-75))/85).length_squared())
	var q = (p-POND)/Vector2(57,61)
	var shore = q.length()+.045*sin(.15*x+.05*z)+.045*cos(.18*z)
	var y=lerpf(-5.4,rise,smoothstep(.55,1.48,shore))+rim
	# Level the two approaches so the wheelbase can straddle the terrain seam.
	var west=smoothstep(275,326,-x)*(1.-smoothstep(6,23,absf(z-70)))
	var south=smoothstep(274,325,z)*(1.-smoothstep(7,24,absf(x+94)))
	return lerpf(y,27.,maxf(west,south))

func _at(p:Vector2):
	var q = (p+Vector2.ONE*HALF).clamp(Vector2.ZERO,Vector2.ONE*(SIDE-1.001))
	var i = floori(q.y)*SIDE+floori(q.x)
	return lerpf(lerpf(heights[i],heights[i+1],fposmod(q.x,1)),lerpf(heights[i+SIDE],heights[i+SIDE+1],fposmod(q.x,1)),fposmod(q.y,1))

func _point(p:Vector2,h=0.0):
	return Vector3(p.x,_at(p)+h,p.y)

func _pad(p:Vector2,rad:float):
	var base = _at(p)
	for z in range(floori(p.y-rad-4),ceili(p.y+rad+4)):
		for x in range(floori(p.x-rad-4),ceili(p.x+rad+4)):
			var i = (z+HALF)*SIDE+x+HALF
			var d = Vector2(x,z).distance_to(p)
			var keep = maxf(smoothstep(rad,rad+4,d),1.-smoothstep(0,2,_field(Vector2(x,z)).r))
			heights[i] = lerpf(base,heights[i],keep)

func _grade():
	heights.resize(SIDE*SIDE)
	for z in SIDE:
		for x in SIDE:
			heights[z*SIDE+x] = _natural(Vector2(x-HALF,z-HALF))
	for p in [Vector2(1,-23),Vector2(2,23),Vector2(-43,21),Vector2(-42,-18),Vector2(45,28)]:
		_pad(p,11)
	# Reject a whole frontage when the far corner crosses a junction or shore.
	for path in roads:
		for side in [-1,1]:
			var s = rng.randf_range(15,26)
			while s < path.get_baked_length()-12:
				var origin = path.sample_baked(s)
				var front = (path.sample_baked(s+2)-path.sample_baked(s-2)).normalized().orthogonal()*side
				s += rng.randf_range(22,29)
				var p = origin-front*rng.randf_range(13.6,15.2)
				if absf(p.x)>218 or absf(p.y)>193 or (absf(p.x+9)<47 and absf(p.y)<38): continue
				if p.distance_to(Vector2(45,28))<23 or (p.x>25 and p.x<70 and p.y>27 and p.y<78): continue
				if _at(p)<.1 or _field(p).r < 6: continue
				var valid = true
				for l in lots:
					if l.p.distance_squared_to(p)<21*21: valid=false; break
				for offset in [-9,0,9]:
					for depth in [-9,6]:
						var q = p+front.orthogonal()*offset+front*depth
						if _field(q).r<1.6 or _at(q)<-.7: valid=false
				if not valid: continue
				lots.append({"p":p,"front":front})
				_pad(p,6.65)
				var drive = p+front.orthogonal()*6
				_stroke(drive-front*3,drive+front*15,1.48,false)
				_stroke(p+front*4,drive, .65,false)
	print("Planned homes: ",lots.size())


# Collapse each GLB by material once. The transforms used by the old world are
# never loaded. Only the local geometry inside a named building is retained.
func _catalog(file:String,groups:Dictionary,winter=false):
	var source = load(MODELS+file+".glb").instantiate()
	var nodes = source.find_children("*","MeshInstance3D",true,false)
	for key in groups:
		var tools = {}
		for node in nodes:
			if not String(node.name).begins_with(groups[key]) or (not winter and "Snow" in node.name) or "LOD1" in node.name: continue
			var xf = node.transform
			var parent = node.get_parent()
			while parent != source:
				xf = parent.transform*xf
				parent = parent.get_parent()
			for i in node.mesh.get_surface_count():
				var mat = node.mesh.surface_get_material(i)
				if not winter and mat and "Snow" in mat.resource_name: continue
				if not tools.has(mat):
					var tool = SurfaceTool.new()
					tool.begin(Mesh.PRIMITIVE_TRIANGLES)
					tool.set_material(mat)
					tools[mat]=tool
				tools[mat].append_from(node.mesh,i,xf)
		var merged = ArrayMesh.new()
		for t in tools.values(): t.commit(merged)
		var aabb = merged.get_aabb()
		if not winter and key in ["birch","pine","spruce","bush"]:
			for index in merged.get_surface_count():
				var slot = merged.surface_get_material(index).resource_name
				var summer = StandardMaterial3D.new()
				summer.cull_mode=BaseMaterial3D.CULL_DISABLED
				var leaf = {"pine":"365333","birch":"64792e","spruce":"274338","bush":"5a7229"}
				if "foliage" in slot.to_lower():
					summer.albedo_color=Color(leaf[key])
					summer.roughness=.94
				else: summer.albedo_color=Color("ccc2a9" if key=="birch" else "513f2c")
				merged.surface_set_material(index,summer)
		pieces[key]=merged
		bounds[key]=aabb
	source.free()

func _models():
	_catalog("studio/hero-house-dca96d3ded71c6de37f2f03927c08de7",{"hero":""})
	_catalog("act1/neighbor-house-a-pbr-v2",{"house":""})
	_catalog("act1/neighbor-outbuilding-b-pbr-v1",{"barn":""})
	_catalog("act1/neighbor-outbuilding-c-pbr-v1",{"shed":""})
	_catalog("agent_b_act1/agentb_village_buildings_kit",{"bath":"Banya_","well":"Well_","clinic":"Fap_","logs":"WoodpileBabai_","gable":"HouseA3_","long":"HouseA7_"})
	_catalog("agent_b_act1/agentb_foliage_kit",{"birch":"Birch_1_","spruce":"Spruce_1_","pine":"Pine_2_","bush":"Shrub_1_"})
	var mat = StandardMaterial3D.new()
	mat.vertex_color_use_as_albedo = true
	mat.roughness = .86
	unit.material = mat
	pieces["board"]=unit

func _batch(key:String,xf:Transform3D,color=Color.WHITE):
	var tile = Vector2i(floori(xf.origin.x/96),floori(xf.origin.z/96))
	var id = key+str(tile) if key in ["needles","willow","barn","shed","board","grass","bush","birch","spruce","pine"] else key
	if not batches.has(id): batches[id]={"kind":key,"xf":[],"colors":[]}
	batches[id].xf.append(xf)
	batches[id].colors.append(color)

func _publish():
	for b in batches.values():
		var mm = MultiMesh.new()
		mm.transform_format = MultiMesh.TRANSFORM_3D
		mm.use_colors = b.kind in ["board","grass"]
		mm.mesh = pieces[b.kind]
		mm.instance_count = b.xf.size()
		for i in mm.instance_count:
			mm.set_instance_transform(i,b.xf[i])
			if mm.use_colors: mm.set_instance_color(i,b.colors[i])
		var node = MultiMeshInstance3D.new()
		node.multimesh = mm
		if b.kind in ["grass","bush"] or b.kind.begins_with("flower_"):
			node.visibility_range_end = 164 if b.kind=="bush" else 88
			node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(node)
	print("Batches ",batches.size())
	batches.clear()

func _box(p:Vector3,size:Vector3,paint:String,rot=Basis.IDENTITY):
	_batch("board",Transform3D(rot.scaled_local(size),p),Color(paint).srgb_to_linear())

func _beam(a:Vector3,b:Vector3,thick:float,paint:String):
	_box((a+b)*.5,Vector3(thick,thick,a.distance_to(b)),paint,Basis.looking_at(b-a,UP))

func _solid(p:Vector3,size:Vector3,rot=Basis.IDENTITY):
	var col = CollisionShape3D.new()
	var shape = BoxShape3D.new()
	shape.size = size
	col.shape = shape
	col.transform = Transform3D(rot,p)
	if OS.is_debug_build():
		# Let chassis and pedestrian contact reports identify generated obstacles.
		col.name = "Solid_%d_x%d_z%d_w%d_d%d" % [terrain_body.get_child_count(),roundi(p.x*10),roundi(p.z*10),roundi(size.x*10),roundi(size.z*10)]
	terrain_body.add_child(col)

func _place(key:String,p:Vector2,angle:float,scale_by=1.,solid=false):
	var b = bounds[key]
	var rot = Basis(UP,angle)
	var centre = _point(p,-.04)+UP*b.size.y*.5*scale_by
	_batch(key,Transform3D(rot.scaled(Vector3.ONE*scale_by),centre-rot*b.get_center()*scale_by))
	if solid:
		var size = b.size*scale_by
		_solid(centre,Vector3(size.x*.89,size.y,size.z*.90),rot)
		_box(_point(p,-.19),Vector3(size.x*.85,.46,size.z*.86),"635c51",rot)

func _fence(a:Vector2,b:Vector2,paint:String,tall:float,slat:bool):
	var n = ceili(a.distance_to(b)/2.3)
	var dir = (b-a).normalized()
	var rot = Basis(UP,-dir.angle())
	var seg = a.distance_to(b)/n
	_solid(_point((a+b)*.5,tall*.43),Vector3(seg*n,tall,.115),rot)
	for j in n+1:
		var start = a.lerp(b,float(j)/n)
		_box(_point(start,tall*.5),Vector3(.126,tall+.24,.126),"534639",rot)
		if j == n: break
		for h in [.22,.78]:
			_beam(_point(start,tall*h),_point(start+dir*seg,tall*h),.073,"6b5945")
		var count = 11 if slat else 8
		for k in count:
			var q = start+dir*seg*(k+.5)/count
			var height = tall+rng.randf_range(-.034,.034)
			_box(_point(q,height*.5),Vector3(seg/count*(.72 if slat else .97),height,.047),paint,rot)

func _settle():
	for i in lots.size():
		var p = lots[i].p
		var f = lots[i].front
		var side = f.orthogonal()
		var angle = atan2(f.x,f.y)
		if p.x < -130 and p.y < 30 and p.y > -105:
			_building(p,angle,"villa",i)
			_stroke(p+f*5,p+f*15,1.6,false)
			for k in [-1,1]:
				_tree(p+side*8.6*k,9)
			continue
		var key = ["house","hero","long","house","gable","house","hero"][rng.randi_range(0,6)]
		_place(key,p-side*1.35,angle,rng.randf_range(7.5,8.5)/maxf(bounds[key].size.x,bounds[key].size.z),true)
		var shed = ["bath","shed","barn"][i%3]
		_place(shed,p+side*5.45-f*5.7,angle,4.35/maxf(bounds[shed].size.x,bounds[shed].size.z),true)
		# Kitchen gardens run behind the house, away from the gate.
		if i%4!=0:
			for row in 4:
				var patch = p-side*(1+row*1.35)-f*7.42
				var slope = atan2(_at(patch-f*1.6)-_at(patch+f*1.6),3.2)
				_box(_point(patch,.035),Vector3(1.08,.12,3.4),"58422c",Basis(UP,angle)*Basis(Vector3.RIGHT,slope))
				for k in 6:
					_place("bush",patch+f*(k*.55-1.42),k,.26+.08*sin(k+i))
		var paint = COLORS[rng.randi_range(0,COLORS.size()-1)]
		var edge = p+f*6.7
		_fence(edge-side*9.2,edge+side*3.86,paint,rng.randf_range(1.05,1.56),i%3!=0)
		_fence(edge+side*8.15,edge+side*9.2,paint,1.25,false)
		_fence(edge-side*9.2,p-side*9.2-f*7,paint,1.22,true)
		if i%2==0: _place("logs",p-side*6.35-f*2,angle,.82)
		if i%6==0: _place("well",p-side*6.28+f*3,angle,.86)
		for j in 3:
			_tree(p-side*rng.randf_range(5.5,8)-f*rng.randf_range(1.,8.),rng.randf_range(5.,10.))
		for j in 6:
			_place("bush",edge-side*rng.randf_range(-3,8.6)-f*.56,rng.randf_range(0,TAU),rng.randf_range(.62,1.26))
	_place("clinic",Vector2(-43,21),PI,.96,true)
	_building(Vector2(1,-23),0,"museum",0)
	_building(Vector2(-42,-18),0,"hotel",0)
	_building(Vector2(45,28),0,"cafe",0)
	_centre(Vector2(2,23),true)
	_stroke(Vector2(1,-15),Vector2(-2,-9),2.1,false)
	_stroke(Vector2(2,16),Vector2(2,10),2.5,false)
	_stroke(Vector2(-43,15),Vector2(-43,5),1.85,false)
	_powerlines()
	_fence(Vector2(-9,14),Vector2(-1,14),"e1d6b7",.9,true)
	_fence(Vector2(5,14),Vector2(14,14),"e1d6b7",.9,true)
	_fence(Vector2(14,14),Vector2(14,34),"e1d6b7",.9,true)
	_fence(Vector2(-9,14),Vector2(-9,34),"e1d6b7",.9,true)
	_fence(Vector2(-9,34),Vector2(14,34),"e1d6b7",.9,true)
	for j in 16:
		_place("bush",Vector2(-7+j*1.25,35.6),j,.92+sin(j)*.34)

func _centre(p:Vector2,tower:bool):
	# A summer massing study using the existing hall's ridge and eave dimensions.
	var base = _point(p)
	var rot = Basis(UP,deg_to_rad(15.1725) if tower else 0.)
	var wall = "eee0bc" if tower else "b47456"
	var roof = "39756a" if tower else "595b61"
	var h = 4.62 if tower else 6.8
	var width = 14.2 if tower else 18.6
	var front = -1 if tower else 1
	_box(base+UP*h*.5,Vector3(width,h,10.4),wall,rot)
	_solid(base+UP*h*.5,Vector3(width,h,10.4),rot)
	_box(base+UP*.19,Vector3(width+.24,.54,10.6),"7d7568",rot)
	for i in range(1,23):
		_box(base+UP*(h+i*.099),Vector3(width,.105,10.4*(1.-i/23.)) ,wall,rot)
	for sign_z in [-1,1]:
		_box(base+rot*Vector3(0,h+1.12,2.88*sign_z),Vector3(width+1,.18,6.35),roof,rot*Basis(Vector3.RIGHT,sign_z*.39))
		for level in (1 if tower else 2):
			for j in [-3,-2,-1,1,2,3]:
				var c = base+rot*Vector3(j*width*.138,2.32+level*3.03,5.23*sign_z)
				_box(c,Vector3(1.44,2.06,.14),"f2e7d2",rot)
				_box(c,Vector3(1.22,1.86,.19),"354e56",rot)
				_box(c,Vector3(.055,1.86,.21),"ebe2c7",rot)
				_box(c+UP*.39,Vector3(1.22,.056,.21),"ebe2c7",rot)
	_box(base+rot*Vector3(0,1.25,5.27*front),Vector3(2.07,2.5,.18),"5a4031",rot)
	_box(base+rot*Vector3(0,2.84,6.2*front),Vector3(3.75,.2,2.4),roof,rot)
	for side in [-1,1]:
		_box(base+rot*Vector3(side*1.58,1.4,7.2*front),Vector3(.16,2.8,.16),"efe3cc",rot)
	for side in [-1,1]:
		for level in (1 if tower else 2):
			for j in [-1,0,1]:
				var c = base+rot*Vector3((width*.5+.035)*side,2.26+level*3.03,2.43*j)
				_box(c,Vector3(.14,2.,1.43),"ebe3cd",rot)
				_box(c,Vector3(.186,1.82,1.19),"304348",rot)
				_box(c,Vector3(.23,1.85,.055),"e2dbc8",rot)
				_box(c+UP*.38,Vector3(.23,.05,1.24),"e2dbc8",rot)
				_box(c-UP*.98,Vector3(.48,.08,1.58),"d2cabc",rot)
		for z in [-5.19,5.19]:
			_box(base+rot*Vector3(width*.5*side,h*.5,z),Vector3(.28,h,.28),"ebe6ce",rot)
		_box(base+rot*Vector3(width*.5*side,h-.18,0),Vector3(.36,.22,10.48),"f7eddb",rot)
		_box(base+rot*Vector3(0,h-.19,side*5.26),Vector3(width+.3,.24,.31),"f7eddb",rot)
		_box(base+rot*Vector3(0,h+.04,side*5.79),Vector3(width+1,.18,.19),"324743",rot)
		for j in range(-9,10):
			_box(base+rot*Vector3(j*width/18,h+1.23,side*2.88),Vector3(.043,.079,6.27),"425c54" if tower else "535754",rot*Basis(Vector3.RIGHT,side*.39))
	if tower:
		var c = base+rot*Vector3(3.72,0,0)
		_tier(c,5.6,12.85,1.15,1.15,"e6d4ad")
		_tier(c,12.85,13.3,1.24,1.81,roof)
		_tier(c,13.3,15.92,1.01,1.01,"414e48")
		for i in 8:
			var axis = Basis(UP,i*PI/4.)
			_box(c+axis*Vector3(0,14.61,1.08),Vector3(.19,2.7,.19),"f4ead6",axis)
			_box(c+axis*Vector3(0,13.72,1.54),Vector3(1.33,.79,.07),"ede1cb",axis)
		_tier(c,15.88,16.18,1.71,1.6,"e2ddc7")
		_tier(c,16.18,21.88,1.66,.08,roof)
		_tier(c,21.88,22.94,.07,.027,"bc914a")

func _tier(base:Vector3,bottom:float,top:float,r0:float,r1:float,paint:String):
	var node = MeshInstance3D.new()
	var mesh = CylinderMesh.new()
	mesh.radial_segments=8
	mesh.top_radius=r1
	mesh.bottom_radius=r0
	mesh.height=top-bottom
	var mat = StandardMaterial3D.new()
	mat.albedo_color=Color(paint)
	mesh.material=mat
	node.mesh=mesh
	node.position=base+UP*(top+bottom)*.5
	add_child(node)

func _powerlines():
	for i in [0,1,2,3,4,5]:
		var path = roads[i]
		var last = null
		for k in range(14,int(path.get_baked_length()),31):
			var p = path.sample_baked(k)
			var side = (path.sample_baked(k+1)-path.sample_baked(k-1)).normalized().orthogonal()
			var q = p+side*(5.2 if i==0 else 4.6)
			if _field(q).r < .95 or _field(q).g<.3 or q.length()>240: continue
			var tip = _point(q,7.45)
			_box(tip-UP*3.74,Vector3(.19,7.6,.19),"756e62")
			_box(tip,Vector3(1.63,.105,.12),"52483c",Basis(UP,-side.angle()))
			_solid(tip-UP*3.74,Vector3(.19,7.6,.19))
			for j in [-1,1]:
				var end = tip+Vector3(side.x,0,side.y)*.65*j+UP*.23
				_box(end-UP*.15,Vector3(.115,.36,.115),"4b4945")
				if last!=null and last.distance_to(tip)<68:
					var a = last+end-tip
					var prev = a
					for m in range(1,10):
						var t = m/9.
						var next = a.lerp(end,t)-UP*(t*(1.-t)*3.1)
						_beam(prev,next,.027,"2b2926")
						prev=next
			last = tip


func _tree(p:Vector2,h:float,wood=false):
	var key = "birch"
	if wood or rng.randf()<.2: key="pine" if rng.randf()<.55 else "spruce"
	_place(key,p,rng.randf_range(0,TAU),h/bounds[key].size.y)

func _pond_walk():
	# Follow the west bank down to the actual summer waterline.
	var shore = Vector2(30,46)
	while _at(shore)>WATER+.4 and shore.x<POND.x: shore.x+=.125
	pier_start=shore
	pier_end=shore+Vector2(12.,0)
	_stroke(Vector2(24,46),shore,1.14,false)
	var y=_at(shore)-.06
	for i in 60:
		var centre=Vector3(shore.x+i*.2,y,shore.y)
		_box(centre,Vector3(.191,.096,2.38),"987351" if i%3 else "856443")
		if i%10==0 or i==59:
			for side in [-1,1]:
				_box(centre+Vector3(0,-1.46,side*1.06),Vector3(.145,3.67,.145),"524134")
	for side in [-1,1]:
		_box(Vector3(shore.x+5.9,y-.138,shore.y+side*.92),Vector3(12,.21,.17),"694a31")
	_solid(Vector3(shore.x+5.9,y-.05,shore.y),Vector3(12,.2,2.38))
	# A bench facing the water, with footings outside the approach.
	var edge=shore+Vector2(-3,4)
	for k in [-1,0,1]:
		_box(_point(edge,.47)+Vector3(k*.166,0,0),Vector3(.149,.067,2.3),"a87f57")
		_box(_point(edge,.85+k*.145)+Vector3(-.25,0,0),Vector3(.06,.121,2.3),"895838")
	for k in [-1,1]:
		_box(_point(edge,.16)+Vector3(0,0,.92*k),Vector3(.34,.61,.105),"655343")
		_box(_point(edge,.65)+Vector3(-.29,0,k*.92),Vector3(.086,.95,.08),"393c37")
	_solid(_point(edge,.32),Vector3(.58,.8,2.3))
	_tree(edge+Vector2(-1,3),9.2)
	print("Pier ",shore)

func _landscape():
	var vert = PackedVector3Array()
	var normals = PackedVector3Array()
	var ix = PackedInt32Array()
	vert.resize(SIDE*SIDE)
	normals.resize(SIDE*SIDE)
	ix.resize((SIDE-1)*(SIDE-1)*6)
	for z in SIDE:
		for x in SIDE:
			var i = z*SIDE+x
			vert[i] = Vector3(x-HALF,heights[i],z-HALF)
			normals[i] = Vector3(heights[maxi(i-1,0)]-heights[mini(i+1,heights.size()-1)],2,heights[maxi(i-SIDE,0)]-heights[mini(i+SIDE,heights.size()-1)]).normalized()
			if z==SIDE-1 or x==SIDE-1: continue
			var k = (z*(SIDE-1)+x)*6
			ix[k]=i
			ix[k+1]=i+1
			ix[k+2]=i+SIDE
			ix[k+3]=i+1
			ix[k+4]=i+SIDE+1
			ix[k+5]=i+SIDE
	var data = []
	data.resize(Mesh.ARRAY_MAX)
	data[Mesh.ARRAY_VERTEX] = vert
	data[Mesh.ARRAY_NORMAL] = normals
	data[Mesh.ARRAY_INDEX] = ix
	var land = MeshInstance3D.new()
	land.mesh = ArrayMesh.new()
	land.mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,data)
	var mat = ShaderMaterial.new()
	mat.shader = load(LOCAL+"ground.gdshader")
	mat.set_shader_parameter("grass",load(PAINT+"grass_verge_v2_albedo.png"))
	mat.set_shader_parameter("soil",load(PAINT+"damp_earth_v2_albedo.png"))
	mat.set_shader_parameter("stone",load(PAINT+"mossy_stone_v2_albedo.png"))
	mat.set_shader_parameter("distance_map",ImageTexture.create_from_image(mask))
	mat.set_shader_parameter("span",float(HALF*2))
	land.material_override = mat
	land.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(land)
	var collision = CollisionShape3D.new()
	var shape = HeightMapShape3D.new()
	shape.map_width = SIDE
	shape.map_depth = SIDE
	shape.map_data = heights
	collision.shape = shape
	terrain_body.add_child(collision)
	var pond = MeshInstance3D.new()
	pond.mesh = PlaneMesh.new()
	pond.mesh.size = Vector2(151,153)
	pond.position = Vector3(POND.x,WATER,POND.y)
	var surface = ShaderMaterial.new()
	surface.shader = load(LOCAL+"water.gdshader")
	surface.set_shader_parameter("ripple",load(PAINT+"snow_micro_normal.png"))
	pond.material_override=surface
	add_child(pond)
	_verge()
	for i in 5600:
		var p = Vector2(rng.randf_range(-331,331),rng.randf_range(-331,331))
		var forest = p.length()>194+16*sin(.053*p.x)+21*cos(.047*p.y)
		if _field(p).r<4 or _field(p).g<1 or _at(p)<WATER+.23: continue
		if not forest and (p.distance_to(POND)>74 or rng.randf()<.74): continue
		var taken = false
		for lot in lots:
			if p.distance_squared_to(lot.p)<154: taken=true; break
		if not taken: _tree(p,rng.randf_range(6.,17.),forest)
	for i in 630:
		var theta = rng.randf_range(0,TAU)
		var p = POND+Vector2(cos(theta)*57,sin(theta)*61)*rng.randf_range(.68,1.31)
		if _field(p).g<1 or absf(p.y-pier_start.y)<2.1 or _field(p).r < 3 or _at(p)<WATER-.17 or _at(p)>WATER+2.25: continue
		if _at(p)>WATER+.42 and i%7==0:
			_tree(p,rng.randf_range(4.,9.))
		else:
			_place("bush",p,theta,rng.randf_range(.6,1.6))
	for i in 13:
		var p = Vector2(-4+sin(i*1.1)*1.6,-40-i*3.4)
		_tree(p,rng.randf_range(9.,14.))
	for q in [Vector2(-30,8),Vector2(-34,13),Vector2(-37,30),Vector2(12,13),Vector2(15,18),Vector2(16,23),Vector2(-8,-33),Vector2(14,-21),Vector2(12,-27)]:
		_tree(q,rng.randf_range(7.,11.))

func _verge():
	var tool = SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	var m = StandardMaterial3D.new()
	m.vertex_color_use_as_albedo = true
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	m.roughness=1
	tool.set_material(m)
	for j in 24:
		var anchor = Vector3(rng.randf_range(-.42,.42),-.035,rng.randf_range(-.42,.42))
		var axis = Vector3.RIGHT.rotated(UP,rng.randf_range(0,TAU))
		var tip = anchor+UP*rng.randf_range(.13,.5)+axis.cross(UP)*.14
		tool.set_normal(UP)
		tool.set_color(Color(.41,.44,.28))
		tool.add_vertex(anchor-axis*.015)
		tool.add_vertex(anchor+axis*.015)
		tool.set_color(Color.WHITE)
		tool.add_vertex(tip)
	pieces["grass"]=tool.commit()
	for i in 49000:
		var p = Vector2(rng.randf_range(-220,220),rng.randf_range(-205,205))
		if i<24500:
			var path=roads[i%roads.size()]
			var s=rng.randf_range(1,path.get_baked_length()-1)
			var n=(path.sample_baked(s+1)-path.sample_baked(s-1)).normalized().orthogonal()
			p=path.sample_baked(s)+n*rng.randf_range(3.35,6.45)*(-1 if i%2 else 1)
		var d=_field(p)
		if d.r<.95 or d.g<.35 or _at(p)<WATER-.1: continue
		var tint=Color("858b42").lerp(Color("d4b366"),rng.randf_range(.0,.56)+sin(p.x*.22)*.16)
		var size=rng.randf_range(.55,1.48)
		_batch("grass",Transform3D(Basis(UP,p.x).scaled(Vector3.ONE*size),_point(p)),tint.srgb_to_linear())

func _controls():
	var niva = load("res://assets/generated/urman_niva.glb").instantiate()
	for key in ["NivaBody","NivaInterior","NivaHatch","NivaHood","NivaRack"]:
		var part = niva.find_child(key,true,false)
		if part==null: continue
		var copy = part.duplicate()
		car.add_child(copy)
		for index in copy.mesh.get_surface_count():
			var mat=copy.mesh.surface_get_material(index)
			if mat.resource_name=="NivaEnamel":
				var enamel=mat.duplicate()
				enamel.albedo_color=Color("ad3730")
				enamel.clearcoat_enabled=true
				enamel.clearcoat=.44
				copy.set_surface_override_material(index,enamel)
			elif mat.resource_name=="83988c__glass":
				var glass=StandardMaterial3D.new()
				glass.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA
				glass.albedo_color=Color("304450ab")
				glass.roughness=.13
				copy.set_surface_override_material(index,glass)
	for x in [-.78,.78]:
		for z in [-1.18,1.10]:
			var wheel = Node3D.new()
			wheel.position = Vector3(x,.345,z)
			wheel.add_child(niva.find_child("NivaWheel",true,false).duplicate())
			if x<0: wheel.get_child(0).rotate_y(PI)
			car.add_child(wheel)
			wheels.append(wheel)
	niva.free()
	add_child(driver)
	driver.floor_snap_length=.6
	var col = CollisionShape3D.new()
	col.shape=BoxShape3D.new()
	driver.add_child(col)
	driver.add_child(car)
	add_child(camera)
	camera.fov=67
	camera.far=980
	camera.current=true
	var layer = CanvasLayer.new()
	add_child(layer)
	layer.add_child(hint)
	layer.add_child(atlas)
	atlas.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	atlas.draw.connect(_draw_map)
	atlas.hide()
	layer.add_child(trip)
	trip.position=Vector2(24,18)
	trip.add_theme_font_size_override("font_size",22)
	trip.add_theme_constant_override("outline_size",6)
	hint.set_anchors_preset(Control.PRESET_BOTTOM_LEFT)
	hint.position=Vector2(24,get_viewport().get_visible_rect().size.y-46)
	hint.add_theme_font_size_override("font_size",17)
	hint.add_theme_constant_override("outline_size",6)
	hint.add_theme_color_override("font_outline_color",Color(0,0,0,.68))
	hint.text="M   карта     WASD   движение      1   за рулём      2   пешком      3   облёт · Q/E      R   на въезд      H   скрыть      Esc   курсор"
	_select(0)
	Input.mouse_mode=Input.MOUSE_MODE_CAPTURED

func _select(next:int,reset=false):
	var p=Vector2(driver.position.x,driver.position.z)
	if reset or driver.position==Vector3.ZERO: p=Vector2(-20.25,84)
	if next==2:
		if _outside(p): return
		camera.position=Vector3(127,186,211)
		camera.look_at(Vector3(-15,2,-4))
		yaw=camera.rotation.y
		pitch=camera.rotation.x
	else:
		if mode==2 and not reset:
			var q=Vector2(camera.position.x,camera.position.z)
			if _safe(q) and _field(q).r < -1.3: p=q
		if not _outside(p) and next==0 and (_field(p).r>-.9 or _at(p)<WATER+.25):
			var best_distance=INF
			for road in roads:
				var closest=road.get_closest_point(p)
				if closest.distance_squared_to(p)<best_distance:
					best_distance=closest.distance_squared_to(p)
					var s=road.get_closest_offset(closest)
					var tangent=road.sample_baked(s+1)-road.sample_baked(s-1)
					heading=atan2(-tangent.x,-tangent.y)
					driver.position=_point(closest)
			p=Vector2(driver.position.x,driver.position.z)
		if reset: heading=.16
		if not _outside(p): driver.position=_point(p,.09)
		elif next==0:
			driver.position=ring.get_closest_point(driver.position)+UP*.12
		if next==1 and p.x>=pier_start.x and p.x<=pier_end.x and absf(p.y-pier_start.y)<1.12: driver.position.y=WATER+.55
		driver.velocity=Vector3.ZERO
		car.visible=next==0
		var shape=driver.get_child(0)
		shape.shape.size=Vector3(1.81,1.52,4.04) if next==0 else Vector3(.54,1.72,.54)
		shape.position.y=shape.shape.size.y*.5+.03
		yaw=heading
		pitch=-.16 if next==0 else -.035
	speed=0.
	mode=next
	_view()

func _notification(what):
	if what==NOTIFICATION_APPLICATION_FOCUS_OUT:
		Input.mouse_mode=Input.MOUSE_MODE_VISIBLE

func _input(ev):
	if ev is InputEventKey and ev.pressed and not ev.echo:
		if ev.physical_keycode==KEY_M:
			atlas.visible=not atlas.visible
			atlas.queue_redraw()
			return
		if atlas.visible:
			if ev.physical_keycode==KEY_ESCAPE: atlas.hide()
			return
		match ev.physical_keycode:
			KEY_1: _select(0)
			KEY_2: _select(1)
			KEY_3: _select(2)
			KEY_R: _select(0,true)
			KEY_H:
				hint.visible=not hint.visible
				trip.visible=hint.visible
			KEY_ESCAPE: Input.mouse_mode=Input.MOUSE_MODE_VISIBLE
	if atlas.visible: return
	if ev is InputEventMouseButton and ev.pressed: Input.mouse_mode=Input.MOUSE_MODE_CAPTURED
	if ev is InputEventMouseMotion and Input.mouse_mode==Input.MOUSE_MODE_CAPTURED:
		yaw-=ev.relative.x*.0025
		pitch=clampf(pitch-ev.relative.y*.0025,-1.48,1.28)

func _on_pier(p:Vector2):
	return mode==1 and p.x>=pier_start.x and p.x<pier_end.x-.18 and absf(p.y-pier_start.y)<1.07

func _safe(p:Vector2):
	if _outside(p):
		var near = ring.get_closest_point(Vector3(p.x,driver.position.y,p.y))
		return p.distance_to(Vector2(near.x,near.z)) < (4.5 if maxf(absf(p.x),absf(p.y))<350 else 44.)
	return _on_pier(p) or _at(p)>WATER+.21

func _physics_process(dt):
	if atlas.visible or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED: return
	if Engine.get_physics_frames()%12==0:
		_update_trip()
	var axes=Input.get_vector("move_left","move_right","move_forward","move_backward")
	var fast=Input.is_physical_key_pressed(KEY_SHIFT)
	if mode==2:
		var rise=float(Input.is_physical_key_pressed(KEY_E))-float(Input.is_physical_key_pressed(KEY_Q))
		camera.position+=(camera.basis*Vector3(axes.x,0,axes.y)+UP*rise)*dt*(58 if fast else 19)
		camera.position.x=clampf(camera.position.x,-HALF+1.,HALF-1.)
		camera.position.z=clampf(camera.position.z,-HALF+1.,HALF-1.)
		camera.position.y=clampf(camera.position.y,maxf(WATER,_at(Vector2(camera.position.x,camera.position.z)))+.7,246)
	else:
		var velocity=Vector3.ZERO
		if mode==0:
			var target=-axes.y*(10 if axes.y<0 else 6)
			if Input.is_physical_key_pressed(KEY_SPACE): target=0
			speed=move_toward(speed,target,dt*(12. if target*speed<=0 else 5.))
			var turn=-axes.x*clampf(speed*.28,-1,1)*1.02*dt
			heading+=turn
			yaw+=turn
			if absf(speed)>1: yaw=lerp_angle(yaw,heading,dt*2.8)
			velocity=Vector3.FORWARD.rotated(UP,heading)*speed
			for wheel in wheels: wheel.rotate_x(-speed*dt/.345)
		else:
			heading=yaw
			velocity=Vector3(axes.x,0,axes.y).rotated(UP,yaw)*(7.8 if fast else 3.6)
		driver.rotation.y=heading
		var q=driver.position+velocity*dt
		if not _safe(Vector2(q.x,q.z)):
			velocity=Vector3.ZERO
			speed=0
		velocity.y=minf(driver.velocity.y,0)-dt*22
		driver.velocity=velocity
		driver.move_and_slide()
		if mode==0 and driver.is_on_floor():
			var n=driver.basis.inverse()*driver.get_floor_normal()
			car.basis=car.basis.slerp(Basis(Quaternion(UP,n)),minf(dt*12,1.))
			if driver.get_real_velocity().length()<absf(speed)*.25: speed=0
	_view()

func _view():
	camera.rotation=Vector3(pitch,yaw,0)
	if mode==1: camera.position=driver.position+UP*1.62
	if mode==0:
		var origin=driver.position+UP*1.58
		var dest=origin+camera.basis.z*6.35+UP*.68
		var query=PhysicsRayQueryParameters3D.create(origin,dest,1,[driver.get_rid()])
		var hit=get_world_3d().direct_space_state.intersect_ray(query)
		camera.position=dest if hit.is_empty() else hit.position+hit.normal*.2

func _outside(p:Vector2):
	return maxf(absf(p.x),absf(p.y))>HALF

func box(x,y,z,sx,sy,sz,paint,angle=0.,roll=0.):
	_box(Vector3(x,foundation+y,z),Vector3(sx,sy,sz),paint,Basis(UP,angle)*Basis(Vector3.BACK,roll))

func _building(p,angle,kind,index):
	foundation=_at(p)
	Houses.build(self,p.x,p.y,angle,kind,index)
	_solid(_point(p,2.4),Vector3(14,5,10),Basis(UP,angle))

func _summer():
	_stroke(Vector2(-42,-12),Vector2(-42,6),2.,false)
	var walk=[Vector2(7,6),Vector2(19,11),Vector2(30,34),Vector2(45,38),Vector2(45,46),Vector2(42,60),Vector2(32,77)]
	for i in range(1,walk.size()):
		_stroke(walk[i-1],walk[i],1.45,false)
	# Dancing lawn between the cafe and the landing.
	_stroke(Vector2(41,40),Vector2(49,40),4.1,false)
	for z in [36,44]:
		for x in [39,51]:
			_box(_point(Vector2(x,z),1.85),Vector3(.1,3.8,.1),"674535")
		var last=_point(Vector2(39,z),3.7)
		for j in range(1,17):
			var t=j/16.
			var bulb=_point(Vector2(39,z),3.7).lerp(_point(Vector2(51,z),3.7),t)-UP*.65*sin(PI*t)
			_beam(last,bulb,.026,"413b35")
			_box(bulb-UP*.09,Vector3(.13,.19,.13),["fff0bf","ef8565","8bcac9"][j%3])
			last=bulb
	for k in 6:
		_tree(Vector2(35+k*.6,50+k*3.1),8.5+sin(k))
	# Moored skiff, transverse seats and oars.
	var boat=Vector3(pier_end.x-2.7,WATER+.09,48.5)
	for j in range(-9,10):
		var width=.73-.53*pow(absf(j/9.),2)
		var c=boat+Vector3(j*.21,.13*pow(j/9.,2),0)
		_box(c,Vector3(.22,.19,width*2),"856043")
		for side in [-1,1]:
			_box(c+Vector3(0,.15,width*side),Vector3(.23,.36,.085),"397576")
			_box(c+Vector3(0,.34,width*side),Vector3(.23,.05,.1),"f5d9a1")
		if j in [-5,0,5]: _box(c+UP*.25,Vector3(.29,.065,width*2),"bc9061")
	_beam(boat+Vector3(-1,.48,-.5),boat+Vector3(1,.48,.5),.055,"ddac78")

const AREAS = ["Берёзовая аллея","Сенокос","Сосновый бор","Ферма","Дальний луг","Еловый перевал","Сады","Южный въезд"]

func _countryside():
	var length=ring.get_baked_length()
	for s in range(60,int(length)-60,10):
		var area=floori(8*s/length)
		var center=ring.sample_baked(s)
		var along=(ring.sample_baked(s+1)-ring.sample_baked(s-1)).normalized()
		var lateral=along.cross(UP).normalized()
		for sign_x in [-1,1]:
			var forest=area in [2,5] or (area==7 and sign_x<0)
			var orchard=area==6 or area==0
			var farm=area==3 and sign_x>0 and s%510<120
			if farm:
				if s%30==0:
					var key="barn" if s%60==0 else "shed"
					var b=bounds[key]
					var scale_by=13./maxf(b.size.x,b.size.z)
					var rot=Basis(UP,atan2(-lateral.x,-lateral.z))
					var pos=center+lateral*14+UP*(District.rise(s,14)+b.size.y*.5*scale_by-.25)
					_batch(key,Transform3D(rot.scaled(Vector3.ONE*scale_by),pos-rot*b.get_center()*scale_by))
					_solid(pos,b.size*scale_by,rot)
				continue
			if area==1 and s%70==0:
				for k in 4:
					var d=sign_x*(12+k*5.)
					var pos=center+lateral*d+UP*(District.rise(s,d)+.64)
					for j in 6:
						_box(pos,Vector3(1.55,1.52,.46),"cca45a",Basis(UP,atan2(lateral.x,lateral.z))*Basis(Vector3.RIGHT,j*PI/6))
			for j in (6 if forest else (3 if orchard else 2)):
				var offset=sign_x*(8.+j*11. if orchard else rng.randf_range(8 if forest else 37,72))
				if not forest and not orchard and sin(s*.016+sign_x)<-.4: continue
				var key=("pine" if area==2 else "spruce") if forest else "birch"
				var h=rng.randf_range(10,21) if forest else rng.randf_range(6,12)
				var scale_by=h/bounds[key].size.y
				var rot=Basis(UP,rng.randf_range(0,TAU))
				var pos=center+lateral*offset+UP*(District.rise(s,offset)+h*.5-.48)
				_batch(key,Transform3D(rot.scaled(Vector3.ONE*scale_by),pos-rot*bounds[key].get_center()*scale_by))

func _update_trip():
	var p=Vector2(driver.position.x,driver.position.z)
	var area="Купеческая площадь"
	if _outside(p):
		var s=ring.get_closest_offset(driver.position)
		area="%s   ·   %.1f / %.1f км" % [AREAS[mini(7,floori(8*s/ring.get_baked_length()))],s/1000.,ring.get_baked_length()/1000.]
	elif p.x < -140: area="Верхняя улица   ·   на запад к большому кругу"
	elif p.x > 25: area="Мельничный пруд   ·   кафе и причал"
	elif p.y > 55: area="К площади прямо   ·   у мечети налево к большому кругу"
	elif p.y < -40: area="Северная улица"
	trip.text=area+("     %d км/ч" % roundi(absf(speed)*3.6) if mode==0 else "")

func _draw_map():
	var size=atlas.size
	var center=size*.5
	var local=not _outside(Vector2(driver.position.x,driver.position.z))
	var scale_by=minf(size.x,size.y)/(760. if local else 7100.)
	var offset=center if local else center+Vector2(2760,-2040)*scale_by
	atlas.draw_rect(Rect2(Vector2.ZERO,size),Color("142f2bfa"))
	if local:
		atlas.draw_circle(offset+POND*scale_by,53*scale_by,Color("4e989e"))
		for l in lots:
			atlas.draw_rect(Rect2(offset+(l.p-Vector2(4,4))*scale_by,Vector2(8,8)*scale_by),Color("987954"))
		for road in roads:
			var line=PackedVector2Array()
			for p in road.get_baked_points(): line.append(offset+p*scale_by)
			atlas.draw_polyline(line,Color("f1e2bb"),3.,true)
		for p in [Vector2(-42,-18),Vector2(1,-23),Vector2(45,28)]:
			atlas.draw_circle(offset+p*scale_by,5,Color("ff946d"))
		for item in [[-320,54,"← Большой круг"],[-116,-36,"Отель   Музей"],[48,23,"Кафе"],[53,57,"Причал"],[-78,309,"Большой круг ↓"],[-219,-108,"Верхняя улица"]]:
			atlas.draw_string(ThemeDB.fallback_font,offset+Vector2(item[0],item[1])*scale_by,item[2])
	else:
		var line=PackedVector2Array()
		for p in ring.get_baked_points(): line.append(offset+Vector2(p.x,p.z)*scale_by)
		atlas.draw_polyline(line,Color("f1e2bb"),3.,true)
		for j in 8:
			var p=ring.sample_baked((j+.5)*ring.get_baked_length()/8.)
			atlas.draw_string(ThemeDB.fallback_font,offset+Vector2(p.x,p.z)*scale_by+Vector2(6,-8),AREAS[j])
		atlas.draw_string(ThemeDB.fallback_font,offset,"Деревня")
	var here=offset+Vector2(driver.position.x,driver.position.z)*scale_by
	atlas.draw_circle(here,8,Color("fa653b"))
	atlas.draw_line(here,here-Vector2(sin(heading),cos(heading))*19,Color.WHITE,3)
	atlas.draw_string(ThemeDB.fallback_font,Vector2(24,36),"УРМАН     /     M   вернуться",HORIZONTAL_ALIGNMENT_LEFT,-1,20)
