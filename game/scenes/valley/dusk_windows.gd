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
			panes.append_array([Vector3(-2.815,1.66,-0.45), Vector3(2.815,1.66,0), Vector3(-2.815,1.66,-2.75)])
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
uniform sampler2D shadows_atlas : filter_linear, repeat_disable;
uniform int resident = 0;
uniform float dread = 0.0;
uniform vec3 watcher_target;
varying float gaze;
varying float rise;
varying vec2 pane_metres;
uniform sampler2D droplets : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D linen : source_color, filter_linear_mipmap, repeat_disable;
varying vec3 pane_right;
varying vec3 pane_up;
varying float seed_value;
void vertex() {
	vec3 to_player = watcher_target - MODEL_MATRIX[3].xyz;
	float lateral = dot(to_player,normalize(MODEL_MATRIX[0].xyz));
	float depth = max(0.5,dot(to_player,normalize(MODEL_MATRIX[2].xyz)));
	gaze = lateral / length(vec2(lateral, depth));
	rise = clamp(to_player.y / max(1.0,length(to_player)), -0.5, 0.5);
	pane_metres = vec2(length(MODEL_MATRIX[0].xyz),length(MODEL_MATRIX[1].xyz));
	pane_right = normalize(MODELVIEW_MATRIX[0].xyz);
	pane_up = normalize(MODELVIEW_MATRIX[1].xyz);
	seed_value = fract(dot(MODEL_MATRIX[3].xz, vec2(0.319,0.637)));
}
void fragment() {
	vec2 p = UV;
	float k = seed_value;
	// Raindrops stay on the glass. The curtain sits 6 cm behind it,
	// with a second, deeper plane for the diffuse light in the room.
	vec3 weights = vec3(0.2126,0.7152,0.0722);
	float wet = dot(texture(droplets,p).rgb,weights);
	float relief = wet-dot(textureLod(droplets,p,4.0).rgb,weights);
	vec2 sight = vec2(-dot(VIEW,pane_right),dot(VIEW,pane_up))/max(0.32,dot(VIEW,NORMAL));
	vec2 fabric_uv = p+sight*vec2(0.062,0.046)+relief*vec2(0.026,-0.017);
	vec2 cloth_uv = 1.0-abs(1.0-abs(fabric_uv));
	if (k>0.5) { cloth_uv.x = 1.0-cloth_uv.x; }
	float textile = dot(texture(linen,cloth_uv).rgb,weights);
	vec2 d = p + sight*vec2(0.21,0.15) - vec2(0.18 + 0.64*k, television ? 0.74 : 0.26+0.29*k);
	float glow = 0.29 + 1.24/(1.0+9.0*dot(d,d));
	glow += 0.21*(1.0-smoothstep(0.0,0.48,length(p-vec2(1.0-k,0.8))));
	if (television) {
		float cut = fract(sin(floor(TIME*1.63)*73.7)*213.19);
		glow *= 0.68 + 0.37*cut + 0.07*sin(8.7*TIME) + 0.05*sin(17.2*TIME);
	}
	// Fabric transmits the room light through deep and shallow pleats.
	float edge = min(p.x,1.0-p.x);
	float hem = 0.21+0.18*k+0.085*cos(fabric_uv.y*4.8)+0.014*sin(fabric_uv.y*9.0+k);
	float cloth = 1.0-smoothstep(hem-0.014,hem+0.014,min(fabric_uv.x,1.0-fabric_uv.x));
	float through = mix(0.81+0.19*textile, 0.19+0.61*textile, cloth);
	float turn = smoothstep(0.07*k,0.68+0.27*k,dread);
	float shadow = 0.0;
	if (resident != 0 && turn < 1.0) {
		float phase = TIME*(resident==1 ? 0.48 : 0.39)+k*6.28;
		float shift = television ? 0.21+0.06*sin(phase) : 0.68*sin(phase);
		vec2 local = (p-0.5)*pane_metres + sight*0.068;
		// Window centre 1.32 m above the room floor.
		vec2 uv = vec2(resident==1 ? 0.25 : 0.75,0.34) + (local-vec2(shift,0.0))*vec2(0.25,0.5);
		float mask = texture(shadows_atlas,uv).a;
		mask *= 1.0-smoothstep(0.55,0.75,abs(local.x-shift));
		shadow = mask*mix(0.94,0.77,cloth);
	}
	// The dark figure stops at the curtain. Sample the front of the head
	// independently of the shoulders so it inclines towards a passing viewer.
	vec3 room = tint*energy;
	if (turn > 0.0) {
		float beat = TIME*0.79+k*17.0;
		float pause = smoothstep(0.87,1.0,sin(beat));
		float variant = fract(k*17.82);
		float side = variant > 0.5 ? 1.0 : -1.0;
		float shift = side*0.165+0.082*gaze;
		vec2 q = p-vec2(0.5+shift,0.255+0.155*(variant-0.5)-0.07*rise);
		float neck = smoothstep(0.095,0.32,q.y);
		float cant = side*(0.085+0.17*k+pause*0.13);
		q.x -= gaze*(0.063-0.14*neck)+q.y*cant+0.012*sin(beat);
		q.y += cant*q.x*(1.0-neck);
		q.x += (0.012+pause*0.065)*sin(q.y*9.0+beat)*neck;
		q.x *= mix(0.64,0.79+0.12*k,neck);
		q.y *= 0.59+0.27*variant;
		vec2 atlas = vec2(variant>0.5 ? 0.25 : 0.75,0.24)+q*vec2(0.25,0.5);
		vec4 body = texture(shadows_atlas,atlas);
		float face = dot(body.rgb,weights)*(1.0-neck);
		shadow = mix(shadow,body.a*(0.988-0.20*face),turn);
		room = mix(room,mix(vec3(0.72,0.53,0.31),vec3(0.55,0.68,0.59),k),turn);
		glow = mix(glow,1.35-0.67*length(p-vec2(0.5,0.32)),turn);
		through = mix(through,0.75+0.24*textile-0.15*cloth,turn);
	}
	through *= 1.0-shadow;
	through *= clamp(0.93+relief*1.35,0.52,1.22);
	through *= mix(0.68,1.06,k);
	float rim = min(edge,min(p.y,1.0-p.y));
	through *= 0.55+0.45*smoothstep(0.0,0.13,rim);
	float frame = min(min(abs(p.x-0.5),abs(p.y-0.335)*1.4),rim);
	float aa = clamp(fwidth(p.x),0.002,0.07);
	through *= mix(0.045,1.0,smoothstep(0.018-aa,0.018+aa,frame));
	ALBEDO = vec3(0.05,0.042,0.033);
	ROUGHNESS = clamp(0.26-relief*0.68,0.09,0.46);
	// The lamp and sky break into pinpoints along each bead's edge.
	vec2 slope = vec2(dFdx(relief),dFdy(relief));
	NORMAL = normalize(NORMAL-vec3(slope,0.0)*0.63);
	EMISSION = room*glow*through;
}
"""

static func apply(w) -> void:
	var people := preload("dusk_residents.gd").new()
	w.add_child(people)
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
		mat.set_shader_parameter("shadows_atlas",people.view.get_texture())
		mat.set_shader_parameter("droplets", w.atlas_tiles["glass"])
		mat.set_shader_parameter("linen", w.atlas_tiles["linen"])
		people.materials.append(mat)
		glass.material = mat
		w.pieces["pane"+str(i)] = glass

	var lights := []
	var start := Vector3(w.START.x, 0, w.START.y)
	var dice := RandomNumberGenerator.new()
	dice.seed = 8517
	for key in ["hero", "house", "gable", "long"]:
		if not w.batches.has(key):
			continue
		var panes := _panes(key)
		var kit: bool = key in ["gable", "long"]
		var size := Vector3(0.65, 0.87, 1) if kit else Vector3(0.96, 1.30 if key == "hero" else 1.45, 1)
		var offset := 0.0265 if key == "hero" else 0.027
		for xf: Transform3D in w.batches[key].xf:
			var shade := dice.randi_range(0, 2)
			for i in panes.size():
				if i >= 3 and dice.randf() < 0.43:
					continue
				var yaw := 0.0
				if kit:
					yaw = PI/2 - (0.03491 if key == "gable" else 0.0)
				elif i >= 3:
					yaw = PI/2 if i == 4 else -PI/2
				var rot := Basis(Vector3.UP, yaw)
				var pane := xf * Transform3D(rot.scaled_local(size), panes[i]+rot.z*offset)
				w.shift.register_pane(pane,xf)
				if i == 1:
					lights.append({"pane":pane, "shade":shade, "dist":pane.origin.distance_squared_to(start)})
				else:
					w._batch("pane"+str((shade + (1 if i != 0 else 0))%3), pane)
	lights.sort_custom(func(a, b): return a.dist < b.dist)
	for i in lights.size():
		var pane: Transform3D = lights[i].pane
		var key := "pane"+str(3 if i == 0 else lights[i].shade)
		if i==0 or i%3==2:
			var resident := 1 if i==0 or i%2==1 else 2
			var occupied := key+"_room"+str(resident)
			if not w.pieces.has(occupied):
				var copy: QuadMesh = w.pieces[key].duplicate()
				var material: ShaderMaterial = copy.material.duplicate()
				material.set_shader_parameter("resident",resident)
				people.materials.append(material)
				copy.material = material
				w.pieces[occupied] = copy
			key = occupied
		w._batch(key, pane)
		if i == 0:
			w.tv_pos = pane.origin
		w._window_light(pane, i, lights[i].shade)
