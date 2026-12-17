extends Node3D

# Metres. The teeth point along +X; the polished back runs along Z.
var metal := SurfaceTool.new()
var relief := SurfaceTool.new()
var cut := SurfaceTool.new()
var glint := StandardMaterial3D.new()
var lit := false

func focus(active: bool) -> void:
	lit = active

func _process(dt: float) -> void:
	glint.emission_energy_multiplier = lerpf(glint.emission_energy_multiplier, 1.65 if lit else 0.06, 1.0-exp(-dt*5.0))

func _finish(tool: SurfaceTool, tint: String, rough: float) -> void:
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(tint)
	mat.metallic = 0.76
	mat.emission_enabled=true
	mat.emission=Color(tint)
	mat.emission_energy_multiplier=.21
	mat.metallic_specular = 0.74
	mat.roughness = rough
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	tool.set_material(mat)
	tool.generate_normals()
	tool.index()
	var piece := MeshInstance3D.new()
	piece.mesh = tool.commit()
	add_child(piece)

# Join elliptical cross-sections with a continuous polished bevel.
func _strip(tool: SurfaceTool, rings: Array, radial: Vector3, n: int, shape: float = 1.0) -> void:
	var prev := PackedVector3Array()
	for ring: Vector4 in rings:
		var pts := PackedVector3Array()
		for j in n:
			var a := TAU*j/n
			var x := signf(cos(a))*pow(absf(cos(a)),shape)
			var y := signf(sin(a))*pow(absf(sin(a)),shape)
			var centre := Vector3(ring.x,ring.y,ring.z)
			var height := minf(0.0036,ring.w)
			pts.append(centre+radial*(ring.w*x)+Vector3.UP*(height*y))
		if not prev.is_empty():
			for j in n:
				var k := (j+1)%n
				for v in [prev[j],pts[k],prev[k],prev[j],pts[j],pts[k]]:
					tool.add_vertex(v)
		prev = pts

func _back(z: float) -> float:
	var u := z/0.12
	return -0.024-0.007*(1.0-u*u)-0.002*cos(3.0*PI*u)

func _ready() -> void:
	for tool in [metal,relief,cut]:
		tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	var spine := []
	for i in 121:
		var z := (i-60)*0.002
		var r := 0.0105+0.002*cos(PI*z/0.12)
		var taper := sqrt(maxf(0,1.0-pow(maxf(0.0,(absf(z)-0.112)/0.008),2)))
		spine.append(Vector4(_back(z),0.0036,z,r*taper))
	_strip(metal,spine,Vector3.RIGHT,20,0.42)
	for i in 49:
		var z := (i-24)*0.00465
		var tip := 0.034-0.009*pow(z/0.112,2)
		var root := _back(z)
		var radius := 0.00218 if i==0 or i==48 else 0.00172
		var tooth := [
			Vector4(root,0.0036,z,radius),
			Vector4(root+0.013,0.0034,z,radius),
			Vector4(tip-0.009,0.00195,z,radius*0.68),
			Vector4(tip-0.001,0.00114,z,radius*0.46),
			Vector4(tip,0.00114,z,0.0)]
		_strip(metal,tooth,Vector3.FORWARD,10,0.74)
	for strand in [-2,-1,1,2]:
		var line := []
		for i in 221:
			var z := (i-110)*0.001
			var offset: float = 0.0061*signf(strand) if abs(strand)==2 else strand*0.0039*sin(z*PI/0.018)
			var thickness := 0.00052 if abs(strand)==2 else 0.00039
			line.append(Vector4(_back(z)+offset,0.00706,z,thickness))
		_strip(relief if abs(strand)==2 else cut,line,Vector3.RIGHT,6)
	for i in range(-6,6):
		var z := (i+0.5)*0.018
		var x := _back(z)
		_strip(relief,[Vector4(x,0.007,z-0.0026,0),Vector4(x,0.007,z,0.0014),Vector4(x,0.007,z+0.0026,0)],Vector3.RIGHT,8)
	_finish(metal,"dca553",0.26)
	_finish(relief,"ffd888",0.18)
	_finish(cut,"85501e",0.43)
	glint.albedo_color = Color("ffe6a4")
	glint.emission_enabled = true
	glint.emission = Color("ffce72")
	glint.emission_energy_multiplier = 0.06
	var point := MeshInstance3D.new()
	var bead := SphereMesh.new()
	bead.radius = 0.00134
	bead.height = 0.00268
	bead.material = glint
	point.mesh = bead
	point.position = Vector3(_back(0.045),0.0075,0.045)
	add_child(point)
