extends RefCounted

# The glass and wick belong to the same lamp. Shadowing them with the
# light inside the globe would put the street inside the metal burner.
static func mount(parent:Node3D, model:PackedScene, foot:Vector3):
	var lamp=model.instantiate()
	lamp.position=foot
	parent.add_child(lamp)
	for mesh in lamp.find_children("*","MeshInstance3D",true,false):
		mesh.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		if mesh.name=="Flame":
			var wick=StandardMaterial3D.new()
			wick.shading_mode=BaseMaterial3D.SHADING_MODE_UNSHADED
			wick.albedo_color=Color(1.,.9,.61)
			wick.emission_enabled=true
			wick.emission=Color("ffb959")
			wick.emission_energy_multiplier=12.
			mesh.material_override=wick
	# Small, depth-tested scattering around the luminous part of the glass.
	var bloom=MeshInstance3D.new()
	bloom.mesh=QuadMesh.new()
	bloom.mesh.size=Vector2(.63,.63)
	var glass=ShaderMaterial.new()
	glass.shader=preload("dusk_glass.gdshader")
	bloom.material_override=glass
	bloom.position.y=.115
	bloom.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	bloom.visibility_range_end=34.
	bloom.visibility_range_end_margin=4.
	lamp.add_child(bloom)
