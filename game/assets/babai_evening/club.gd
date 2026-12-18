extends Node3D

# Local coordinates of BuildClubInterior. No new bodies or input handlers.
const BRASS := "d9ad69"
const OAK := "93623d"
const INK := "262328"
const PAPER := "fff0cf"
const RED := "a43932"
var surfaces: Array[StandardMaterial3D] = []
var groups := {}
var lit := Node3D.new()

func _ready() -> void:
	var atlas: Texture2D = load("res://assets/babai_evening/civic.png")
	var image := atlas.get_image()
	if image.is_compressed():
		image.decompress()
	var tile := image.get_size()/2
	for i in 4:
		var crop := image.get_region(Rect2i(Vector2i(i%2,i>>1)*tile,tile))
		crop.generate_mipmaps()
		var mat := StandardMaterial3D.new()
		mat.albedo_texture = ImageTexture.create_from_image(crop)
		mat.roughness = [0.94,0.54,0.87,0.42][i]
		mat.metallic = 0.54 if i==3 else 0.0
		mat.vertex_color_use_as_albedo = true
		if i==0:
			mat.cull_mode = BaseMaterial3D.CULL_DISABLED
			mat.rim_enabled = true
			mat.rim = 0.28
			mat.rim_tint = 0.86
		surfaces.append(mat)
	add_child(lit)
	_stage_dressing()
	_portal()
	_music()
	_lobby()
	_flush()
	# The club's existing wall switch owns both the light and its visible shade.
	call_deferred("_connect_switch")

func _connect_switch() -> void:
	var closest: OmniLight3D
	var dist := INF
	for child in get_parent().get_children():
		if child is OmniLight3D:
			var d: float = child.position.distance_to(Vector3(0,3.65,-3.6))
			if d<dist:
				dist = d
				closest = child
	if closest:
		lit.visible = closest.visible
		closest.visibility_changed.connect(func(): lit.visible = closest.visible)
	else:
		lit.hide()

func _part(p: Vector3, size: Vector3, tint: String, tile:=1, rot:=Basis.IDENTITY, round_body:=false) -> void:
	var key := tile+(4 if round_body else 0)
	if not groups.has(key):
		groups[key] = []
	groups[key].append([Transform3D(rot.scaled_local(size),p),Color(tint).srgb_to_linear()])

func _rod(a: Vector3,b: Vector3,r: float,c:=BRASS,tile:=3) -> void:
	var v := b-a
	_part((a+b)*0.5,Vector3(r,v.length(),r),c,tile,Basis(Quaternion(Vector3.UP,v.normalized())),true)

func _flush() -> void:
	for key in groups:
		var mesh: PrimitiveMesh
		if key>=4:
			var drum := CylinderMesh.new()
			drum.height = 1
			drum.radial_segments = 12
			drum.rings = 0
			mesh = drum
		else:
			mesh = BoxMesh.new()
		mesh.material = surfaces[key%4]
		var mm := MultiMesh.new()
		mm.transform_format = MultiMesh.TRANSFORM_3D
		mm.use_colors = true
		mm.mesh = mesh
		mm.instance_count = groups[key].size()
		for i in mm.instance_count:
			mm.set_instance_transform(i,groups[key][i][0])
			mm.set_instance_color(i,groups[key][i][1])
		var node := MultiMeshInstance3D.new()
		node.multimesh = mm
		node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(node)
	groups.clear()

func _cloth(side: float,upper: bool) -> void:
	var t := SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	t.set_material(surfaces[0])
	var cols := 96
	var rows := 14
	for j in rows+1:
		var v := float(j)/rows
		for i in cols+1:
			var u := float(i)/cols
			var arc := sin(u*TAU)*sin(u*TAU)
			var gather := exp(-pow((v-0.39)*5.3,2))
			var fold := sin(TAU*(u*(12 if upper else 6)+0.085*v))
			var p: Vector3
			if upper:
				p = Vector3(side*(0.34+u*3.98),lerpf(3.28-0.32*arc,3.54,v),-1.388+0.026*fold+0.041*arc)
			else:
				p = Vector3(side*(4.16-u*(1.16-0.63*gather)),0.62+2.86*v+0.019*fold*(1-v),-1.582+fold*(0.057-0.04*gather))
			t.set_color(Color.WHITE.darkened((1-fold)*0.09))
			t.set_uv(Vector2(u*(3.4 if upper else 1.0),v*(0.6 if upper else 2.45)))
			t.add_vertex(p)
			if i>0 and j>0:
				var k := j*(cols+1)+i
				for idx in [k-cols-2,k-1,k,k-cols-2,k,k-cols-1]:
					t.add_index(idx)
			if upper and j==0 and i%2==0:
				_rod(p,p-Vector3(0,.048,0),.012)
	t.generate_normals()
	var cloth := MeshInstance3D.new()
	cloth.mesh = t.commit()
	cloth.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(cloth)

func _portal() -> void:
	for s in [-1.0,1.0]:
		_cloth(s,true)
		_cloth(s,false)
		# Braided stays, dropping down from a knot at the gathered waist.
		for y in [1.71,1.735,1.76]:
			_rod(Vector3(s*3.6,y,-1.545),Vector3(s*4.18,y+.044,-1.545),.019)
		for j in 2:
			var end := Vector3(s*(3.66+j*.09),1.46-j*.08,-1.475)
			_rod(Vector3(s*3.65,1.74,-1.54),end,.014)
			_rod(end,end-Vector3(0,.04,0),.045)
			for k in 7:
				_rod(end-Vector3(0,.04,0),end+Vector3(.009*(k-3),-.135,0),.008)
		# Recessed ash panels and a short splice on the apron.
		for i in 6:
			var x: float = s*(.395+.77*i)
			_part(Vector3(x,.41,-1.382),Vector3(.744,.223,.022),"975d39")
			_part(Vector3(x,.41,-1.365),Vector3(.691,.178,.016),"76402b")
			_part(Vector3(x,.5,-1.354),Vector3(.702,.009,.009),BRASS,3)
		# Overhead spot, clamp, two flags and a recessed lens.
		var at := Vector3(s*2.15,3.76,-.67)
		var aim := Vector3(s*1.12,1.26,-3.44)
		var axis := (aim-at).normalized()
		_rod(at,Vector3(at.x,4.12,at.z),.039,INK)
		_rod(at-axis*.11,at+axis*.13,.19,INK)
		_rod(at+axis*.13,at+axis*.136,.148,"f9d49b",2)
		for b in [-1,1]:
			_part(at+axis*.16+Vector3(.103*b,0,0),Vector3(.008,.20,.14),INK,3,Basis.looking_at(axis))
		var spot := SpotLight3D.new()
		lit.add_child(spot)
		spot.position = at+axis*.19
		spot.basis = Basis.looking_at(axis)
		spot.spot_angle = 33
		spot.spot_range = 5.4
		spot.spot_attenuation = 1.35
		spot.light_color = Color("ffc984" if s<0 else "ffebcb")
		spot.light_energy = 2.6
		spot.distance_fade_enabled = true
		spot.distance_fade_begin = 13
	_part(Vector3(.83,.576,-1.349),Vector3(.38,.045,.009),"ba865a")
	for x in [.69,.97]:
		_rod(Vector3(x,.575,-1.344),Vector3(x,.575,-1.338),.008,INK)

func _music() -> void:
	# Upright piano: 52 white keys and five accidentals per octave.
	var pitch := 1.3/52
	for i in range(1,52):
		var x := 2.75+i*pitch
		_part(Vector3(x,1.421,-4.195),Vector3(.0015,.002,.181),INK,2)
		if i%7 not in [2,5]:
			_part(Vector3(x,1.431,-4.235),Vector3(.014,.022,.118),INK,2)
	_part(Vector3(3.4,1.849,-4.60),Vector3(1.54,.034,.64),"392d2b")
	_part(Vector3(3.4,1.493,-4.257),Vector3(.63,.032,.10),"573928")
	for s in [-1,1]:
		var x: float = 3.4+s*.131
		_part(Vector3(x,1.668,-4.274),Vector3(.26,.318,.009),PAPER,2)
		for staff in 5:
			for line in 5:
				_part(Vector3(x,1.56+staff*.05+line*.005,-4.268),Vector3(.201,.0013,.002),INK,2)
			for note in 8:
				_part(Vector3(x-.09+note*.025,1.57+staff*.05+.009*sin(staff+note*s),-4.266),Vector3(.007,.005,.002),INK,2)
		_rod(Vector3(3.4+s*.048,.676,-4.31),Vector3(3.4+s*.048,.654,-4.17),.026)
	_rod(Vector3(-1.2,.605,-2.75),Vector3(-1.2,.637,-2.75),.284,INK)
	_rod(Vector3(-1.2,1.47,-2.75),Vector3(-1.2,1.53,-2.75),.044)
	_rod(Vector3(-1.2,2.067,-2.67),Vector3(-1.2,2.12,-2.827),.034,INK)
	_rod(Vector3(-1.2,2.117,-2.82),Vector3(-1.2,2.133,-2.865),.056,"bab8ac")

func _lobby() -> void:
	# Two screen-print studies above the existing concert board, clear of the doors.
	for s in [-1,1]:
		var x: float = 2.25+s*.264
		_part(Vector3(x,2.463,3.028),Vector3(.46,.606,.054),OAK)
		_part(Vector3(x,2.463,3.058),Vector3(.412,.56,.009),PAPER,2)
		var ink := RED if s<0 else "27635c"
		_rod(Vector3(x+.071,2.55,3.065),Vector3(x+.071,2.55,3.07),.19,ink,2)
		for j in 8:
			var h := .1+.18*absf(sin(.53*j+s))
			_part(Vector3(x-.157+j*.044,2.23+h*.5,3.074),Vector3(.025,h,.004),INK if s<0 else RED,2)
		for corner in [-1,1]:
			_rod(Vector3(x+.175*corner,2.712,3.064),Vector3(x+.175*corner,2.712,3.071),.015)
	# Behind the cloakroom counter. Keep all existing tokens visible.
	for j in 10:
		var x := -7.25+.23*j
		_rod(Vector3(x,1.73,3.1),Vector3(x,1.68,3.205),.015)
		_rod(Vector3(x,1.68,3.205),Vector3(x,1.729,3.216),.016)
		if j in [1,4,7]:
			_rod(Vector3(x,1.68,3.196),Vector3(x,1.566,3.196),.009)
			for s in [-1,1]:
				_rod(Vector3(x,1.568,3.196),Vector3(x+.193*s,1.49,3.196),.022,OAK,1)
			_rod(Vector3(x-.193,1.49,3.196),Vector3(x+.193,1.49,3.196),.012,OAK,1)
	for i in 3:
		_part(Vector3(-5.43,1.061+.031*i,4.962),Vector3(.315,.03,.202),["48665e","b9a375","8a4538"][i])
	# Customer-facing ledge and brass change tray on the existing ticket desk.
	_part(Vector3(6.8,1.105,4.32),Vector3(1.33,.047,.18),OAK)
	_rod(Vector3(6.62,1.13,4.315),Vector3(6.62,1.148,4.315),.147)
	for i in 6:
		_part(Vector3(7.11,1.133+.008*i,4.317),Vector3(.157,.007,.084),PAPER,2)
	_part(Vector3(7.15,1.179,4.317),Vector3(.009,.004,.081),RED,2)

func _stage_surface(i:int, tint:String) -> StandardMaterial3D:
	var m=StandardMaterial3D.new()
	m.albedo_texture=preload("stage.png")
	m.uv1_scale=Vector3(.489,.489,1)
	m.uv1_offset=Vector3(.005+.5*(i%2),.005+.5*(i>>1),0)
	m.albedo_color=Color(tint)
	m.cull_mode=BaseMaterial3D.CULL_DISABLED
	m.roughness=.91 if i<2 else .65
	return m

func _stage_dressing():
	var hall=get_parent()
	var portrait=hall.find_child("StageTukay",true,false)
	if portrait:
		portrait.visible=false
	var titles={"КАССА":"Касса","ГАРДЕРОБ · ЧИК":"Киенү бүлмәсе","КОСТЮМЕРНАЯ":"Костюмнар","ИНСТРУМЕНТЫ":"Уен кораллары","ЗАЛ · 96 УРЫН":"Зал · 48 урын","Сцену собрал Габдулла Сабиров":"Сәхнәне Габдулла Сабиров корган","Наҗия апа — не трогать, ещё дошью":"Наҗия апа — тимәгез, тегеп бетерәм","САБАНТУЙ":"Сабантуй"}
	for sign_node in hall.find_children("*","Node3D",true,false):
		if not sign_node.has_meta("readableText"): continue
		var title=sign_node.get_meta("readableText")
		if not titles.has(title): continue
		var paper=sign_node.find_child("HandmadeFace",true,false)
		if not paper: continue
		var words=titles[title]
		var line=["Тоз","Борыч","Киенү бүлмәсе","Костюмнар","Уен кораллары","Зал · 48 урын","Сабантуй","Касса"].find(words)
		if line>=0:
			var sheet=StandardMaterial3D.new()
			sheet.cull_mode=BaseMaterial3D.CULL_DISABLED
			sheet.albedo_texture=preload("labels.png")
			sheet.uv1_scale=Vector3(.9,.107,1)
			sheet.uv1_offset=Vector3(.05,line*.124+.008,0)
			paper.material_override=sheet
			sign_node.set_meta("readableText",words)
	for band in hall.find_children("*FlagBand*","MeshInstance3D",true,false):
		band.visible=false
	# Both imported flags include the pole. Godot renames the second sibling.
	for pole in hall.get_children():
		if pole is MeshInstance3D and abs(abs(pole.position.x)-4.2)<.01 and abs(pole.position.z+5.3)<.01 and abs(pole.position.y-2.)<.01:
			pole.visible=false
	for side in [-1,1]:
		_rod(Vector3(side*4.2,.6,-5.3),Vector3(side*4.2,3.36,-5.3),.038)
		_part(Vector3(side*4.2,.625,-5.3),Vector3(.32,.05,.32),BRASS,3,Basis.IDENTITY,true)
		var cuts=[0.,.46875,.53125,1.] if side<0 else [0.,1./3.,2./3.,1.]
		var hues=["218054","ffffff","ffffff"] if side<0 else ["ffffff","2354ac","ffffff"]
		for stripe in 3:
			var t=SurfaceTool.new()
			t.begin(Mesh.PRIMITIVE_TRIANGLES)
			for i in 48:
				for j in 8:
					for k in [0,1,2,2,1,3]:
						var u=(i+k%2)/48.
						var v=lerpf(cuts[stripe],cuts[stripe+1],(j+(k>>1))/8.)
						var wave=sin(17.*u+v*1.6)+.4*sin(u*32.-v)
						t.set_uv(Vector2(u,v))
						t.add_vertex(Vector3(side*(4.2-u*(.52-.085*v)),3.26-.6*v-.66*pow(u,1.52)+.021*u*wave,-5.27+u*(.155+.095*wave)))
			t.generate_normals()
			var panel=MeshInstance3D.new()
			panel.mesh=t.commit()
			panel.material_override=_stage_surface(0 if stripe==2 else 1,hues[stripe])
			add_child(panel)
	for cabinet in hall.find_children("*Speaker*","MeshInstance3D",true,false):
		var pos=to_local(cabinet.global_position)
		if abs(abs(pos.x)-2.78)>.12: continue
		cabinet.visible=false
		var shell=MeshInstance3D.new()
		shell.mesh=BoxMesh.new()
		shell.mesh.size=Vector3(.6,1.,.5)
		shell.position=pos
		shell.material_override=_stage_surface(3,"ffffff")
		add_child(shell)
		var grille=MeshInstance3D.new()
		grille.mesh=QuadMesh.new()
		grille.mesh.size=Vector2(.555,.57)
		grille.position=pos+Vector3(0,-.153,.254)
		grille.material_override=_stage_surface(2,"ffffff")
		add_child(grille)
		_part(pos+Vector3(0,.285,.253),Vector3(.42,.16,.022),"151516",3)
		for j in 6:
			_part(pos+Vector3(0,.23+.022*j,.269),Vector3(.385,.006,.014),"55504b",3)
