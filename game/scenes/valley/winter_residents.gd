extends Node3D
## Quiet passers-by from the small legacy winter kit. Read its rest meshes
## without spawning the entire cast, skeletons or campaign-specific behaviors.
const KIT = "res://assets/generated/urman_character_kit.glb"
# Ground anchor, yaw in degrees (+Z is forward), source costume, coat, scarf.
const PEOPLE = [
	[Vector2(48,-16.5), -25., "ArchiveClerk", "733e39", "d5b68c"],
	[Vector2(-34,-9), 34., "CouncilElder", "33414a", "875541"],
	[Vector2(6,84), -104., "Gulsina", "525842", "995757"],
	[Vector2(102,-6), -52., "CouncilWitness", "48576a", "b88447"],
	[Vector2(76.6,-129), -36., "CouncilWitness", "bc5c22", "e7c68b"],
	[Vector2(79,-214), -67., "PactKeeper", "403d38", "55504a"]
]
const FACE = ["Head", "Hair", "FaceBeard", "FaceBrows", "FaceEyes", "Hat"]
# The kit also includes retired stand-in facial features. Keep the sculpted
# portrait with its actual eyes, as in GeneratedCharacterKitDressing.
const SKIP = ["FaceEyeIrisL", "FaceEyeIrisR", "FaceEyeWhiteL", "FaceEyeWhiteR",
	"FaceNoseBridge", "FaceNoseTip", "FaceMouthLine", "EarL", "EarR", "CoatHem"]

var world
var people = []
var clock = 0.
var wait = 0.
var wool = StandardMaterial3D.new()

func setup(village):
	world = village
	wool.vertex_color_use_as_albedo = true
	wool.roughness = .93
	var state = load(KIT).get_state()
	var kit = {}
	for i in state.get_node_count():
		var tags = String(state.get_node_name(i)).split("_")
		if tags.size() != 3 or tags[2] != "LOD0" or tags[1] in SKIP: continue
		for j in state.get_node_property_count(i):
			if state.get_node_property_name(i,j) != &"mesh": continue
			if not kit.has(tags[0]): kit[tags[0]] = {}
			kit[tags[0]][tags[1]] = state.get_node_property_value(i,j)
			break
	for spec in PEOPLE:
		var pieces = kit.get(spec[2],{})
		if not pieces.has("Head") or not pieces.has("BootLeft") or not pieces.has("BootRight"):
			push_warning("Missing winter costume " + spec[2])
			continue
		_person(spec,pieces,kit.get("CouncilElder",{}).get("Hat"))
	print("winter-residents count=",people.size())
	_process(0.)

func _person(spec, pieces, spare_hat):
	# The bind board puts all actors side by side. Rebase the mesh vertices
	# around each actor's own boots before applying village coordinates.
	var left = pieces.BootLeft.get_aabb()
	var right = pieces.BootRight.get_aabb()
	var axis = (left.get_center().x + right.get_center().x) * .5
	var stance = right.get_center().x - axis
	var base = Node3D.new()
	base.name = "Neighbour" + str(people.size()+1)
	add_child(base)
	base.position = world._point(spec[0], -minf(left.position.y,right.position.y)-.018)
	base.rotation.y = deg_to_rad(spec[1])
	var torso = Node3D.new()
	torso.position.y = .79
	base.add_child(torso)
	var head = Node3D.new()
	var skull = pieces.Head.get_aabb()
	var neck = skull.position.y + .035
	head.position.y = neck - torso.position.y
	torso.add_child(head)
	var layers = [SurfaceTool.new(),SurfaceTool.new(),SurfaceTool.new()]
	for layer in layers:
		layer.begin(Mesh.PRIMITIVE_TRIANGLES)
		layer.set_material(wool)
	if not pieces.has("Hat") and spare_hat != null: pieces["Hat"] = spare_hat
	for key in pieces:
		var mesh = pieces[key]
		var layer = 2 if key in FACE else (0 if key.begins_with("Boot") or key.begins_with("Trouser") else 1)
		var parent = [base,torso,head][layer]
		var origin = Vector3(axis, [0.,torso.position.y,neck][layer], 0.)
		var fit = Vector3.ONE
		var shift = Vector3.ZERO
		var paint = spec[3]
		if key == "Hat":
			var hat = mesh.get_aabb()
			if hat.size.x > .34:
				# Same fit as the legacy fur cap, also on the two bare heads.
				fit = Vector3(.635,.63,.77)
				origin.x = hat.get_center().x
				origin.y = hat.position.y
				shift = Vector3(0,skull.end.y - neck - .078,-.013)
			paint = "463e36" if spec[2] != "Gulsina" else "83554d"
		elif key in ["FaceBrows","Hair","FaceBeard"]:
			paint = "827368" if spec[2]=="CouncilElder" else "392d26"
		elif key == "ScarfBand":
			paint = spec[4]
			fit.x = 1.12
		elif key.begins_with("HeadHand") or key.begins_with("Boot"):
			paint = "302e2d"
		elif key.begins_with("Trouser"): paint="353744"
		elif key != "Body" and not key.begins_with("Sleeve"): paint=Color(spec[3]).darkened(.21).to_html(false)
		if layer == 0:
			shift.x = signf(mesh.get_aabb().get_center().x-axis)*(.114-stance)
		var transform_local = Transform3D(Basis.IDENTITY.scaled(fit),shift - origin*fit)
		for surface in mesh.get_surface_count():
			if key == "Head" or key == "FaceEyes":
				# Preserve UVs and the original face and eye textures.
				var a = mesh.surface_get_arrays(surface)
				a[Mesh.ARRAY_BONES] = null
				a[Mesh.ARRAY_WEIGHTS] = null
				for k in range(Mesh.ARRAY_CUSTOM0,Mesh.ARRAY_CUSTOM3+1): a[k]=null
				var portrait = ArrayMesh.new()
				portrait.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,a)
				portrait.surface_set_material(0,mesh.surface_get_material(surface))
				_draw(parent,portrait).transform = transform_local
			else:
				_append(layers[layer],mesh.surface_get_arrays(surface),transform_local,Color(paint).srgb_to_linear())
	for index in layers.size():
		_draw([base,torso,head][index],layers[index].commit())
	people.append([base,torso,head])

func _append(batch, arrays, xf:Transform3D, tint:Color):
	var verts:PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var normals:PackedVector3Array = arrays[Mesh.ARRAY_NORMAL]
	var indices = arrays[Mesh.ARRAY_INDEX]
	var inverse = xf.basis.inverse().transposed()
	batch.set_color(tint)
	for k in (indices.size() if indices != null else verts.size()):
		var i = indices[k] if indices != null else k
		batch.set_normal((inverse*normals[i]).normalized())
		batch.add_vertex(xf * verts[i])

func _draw(parent, mesh):
	var item = MeshInstance3D.new()
	item.mesh = mesh
	parent.add_child(item)
	return item

func _process(dt):
	clock += dt
	wait -= dt
	if wait>0: return
	wait = .083 if world.low else .05
	var eye = world.camera.global_position
	for i in people.size():
		var who = people[i]
		var d = who[0].global_position.distance_squared_to(eye)
		who[0].visible = d < (4900. if world.low else 10000.)
		if d > 38.*38.: continue
		var t = clock + i*5.312
		var breath = sin(t*(1.68 + i*.072))
		who[1].position.y = .79 + .0028 * breath
		who[1].rotation.z = .012*sin(.54*t)
		who[1].rotation.x = .023 + .006*breath
		var glance = smoothstep(.44,.8,sin(.75*t))
		who[2].rotation.y = .38*glance*sin(.29*t) + .038*sin(t*.97)
		who[2].rotation.x = .046 + .16*smoothstep(.57,.88,sin(.38*t+.4))
