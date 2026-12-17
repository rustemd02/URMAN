extends RefCounted

# Local centres from HeroHouse_*_Glass_LOD0 and VariantA_*_Recess_LOD0.
# A3 and A7 glass is baked into the kit coordinates (front faces +X).
static func _panes(key: String) -> Array:
	var panes := []
	match key:
		"hero":
			for x in [0.808, 2.658, 4.508]:
				panes.append(Vector3(x, 1.686, 1.0485))
			panes.append_array([Vector3(-2.5245,1.686,-2.034), Vector3(5.8405,1.686,-1.734)])
		"house":
			for x in [-1.74, 0, 1.74]:
				panes.append(Vector3(x, 1.655, 1.115))
			panes.append_array([Vector3(-2.815,1.66,-0.45), Vector3(2.815,1.66,0)])
		"gable":
			for i in 3:
				panes.append(Vector3(-6.2615-0.0803*i, 1.88, -11.7125+2.2986*i))
		"long":
			for i in 3:
				panes.append(Vector3(-6.94, 1.88, -44.9+2.4*i))
	return panes

const WINDOW_SHADER := """
shader_type spatial;
uniform vec3 tint : source_color;
uniform float energy;
uniform bool television;
varying float seed_value;
void vertex() {
	seed_value = fract(dot(MODEL_MATRIX[3].xz, vec2(0.319,0.637)));
}
void fragment() {
	vec2 p = UV;
	float k = seed_value;
	vec2 d = p - vec2(0.18 + 0.64*k, television ? 0.74 : 0.26+0.29*k);
	float glow = 0.29 + 1.24/(1.0+9.0*dot(d,d));
	glow += 0.21*(1.0-smoothstep(0.0,0.48,length(p-vec2(1.0-k,0.8))));
	if (television) {
		float cut = fract(sin(floor(TIME*1.63)*73.7)*213.19);
		glow *= 0.68 + 0.37*cut + 0.07*sin(8.7*TIME) + 0.05*sin(17.2*TIME);
	}
	// Fabric transmits the room light through deep and shallow pleats.
	float edge = min(p.x,1.0-p.x);
	float hem = 0.18+0.17*k+0.085*cos(p.y*4.8)+0.014*sin(p.y*9.0+k);
	float cloth = 1.0-smoothstep(hem-0.012,hem+0.012,edge);
	float phase = (p.x+0.028*sin(3.9*p.y+5.0*k))*89.0;
	float folds = 0.62+0.14*cos(phase)+0.055*cos(2.0*phase+0.6);
	float through = mix(1.0, folds, cloth);
	float rim = min(edge,min(p.y,1.0-p.y));
	through *= 0.55+0.45*smoothstep(0.0,0.13,rim);
	float frame = min(min(abs(p.x-0.5),abs(p.y-0.335)*1.4),rim);
	float aa = clamp(fwidth(p.x),0.002,0.07);
	through *= mix(0.045,1.0,smoothstep(0.018-aa,0.018+aa,frame));
	ALBEDO = vec3(0.05,0.042,0.033);
	ROUGHNESS = 0.23;
	EMISSION = tint*energy*glow*through;
}
"""

static func apply(w) -> void:
	var palette := ["ffbe73", "ffda9d", "ffa05f", "84bfff"]
	var shader := Shader.new()
	shader.code = WINDOW_SHADER
	for i in palette.size():
		var glass := QuadMesh.new()
		var mat := ShaderMaterial.new()
		mat.shader = shader
		mat.set_shader_parameter("tint", Color(palette[i]))
		mat.set_shader_parameter("energy", [1.32, 0.96, 0.68, 1.26][i])
		mat.set_shader_parameter("television", i == 3)
		glass.material = mat
		w.pieces["pane"+str(i)] = glass

	var lights := []
	var start := Vector3(-20, 0, 84)
	var dice := RandomNumberGenerator.new()
	dice.seed = 8517
	for key in ["hero", "house", "gable", "long"]:
		if not w.batches.has(key):
			continue
		var panes := _panes(key)
		var kit: bool = key in ["gable", "long"]
		var size := Vector3(0.65, 0.87, 1) if kit else Vector3(0.91, 1.26, 1)
		var offset := 0.033 if key == "hero" else 0.027
		for xf: Transform3D in w.batches[key].xf:
			var shade := dice.randi_range(0, 2)
			for i in panes.size():
				if i != 1 and dice.randf() < 0.43:
					continue
				var yaw := 0.0
				if kit:
					yaw = PI/2 - (0.03491 if key == "gable" else 0.0)
				elif i >= 3:
					yaw = -PI/2 if i == 3 else PI/2
				var rot := Basis(Vector3.UP, yaw)
				var pane := xf * Transform3D(rot.scaled_local(size), panes[i]+rot.z*offset)
				if i == 1:
					lights.append({"pane":pane, "shade":shade, "dist":pane.origin.distance_squared_to(start)})
				else:
					w._batch("pane"+str(shade if i < 3 else (shade+1)%3), pane)
	lights.sort_custom(func(a, b): return a.dist < b.dist)
	for i in lights.size():
		var pane: Transform3D = lights[i].pane
		w._batch("pane"+str(3 if i == 0 else lights[i].shade), pane)
		if i == 0:
			w.tv_pos = pane.origin
		if i >= 3:
			continue
		var lamp := OmniLight3D.new()
		lamp.position = pane.origin + pane.basis.z.normalized()*0.72
		lamp.light_color = Color("84bfff" if i == 0 else "ffc17d")
		lamp.light_energy = 1.25
		lamp.omni_range = 3.8
		lamp.distance_fade_enabled = true
		lamp.distance_fade_begin = 28
		lamp.distance_fade_length = 12
		w.add_child(lamp)
