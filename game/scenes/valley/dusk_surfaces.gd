extends RefCounted

# Preserve author UVs and tangent-space normals. ImageGen detail is in metres,
# independent of how much space each log occupies in the original atlas.
static func apply(w):
	for key in ["hero","house","shed","barn","willow"]:
		var mesh=w.pieces[key]
		for index in mesh.get_surface_count():
			var base=mesh.surface_get_material(index)
			if not base is StandardMaterial3D or not base.albedo_texture: continue
			var mat=ShaderMaterial.new()
			mat.shader=preload("dusk_facade.gdshader")
			mat.set_shader_parameter("oak",w.atlas_tiles.pine)
			mat.set_shader_parameter("metal",w.atlas_tiles.zinc)
			mat.set_shader_parameter("stone",w.atlas_tiles.stone)
			mat.set_shader_parameter("bark",w.atlas_tiles.bark)
			mat.set_shader_parameter("leaf",w.atlas_tiles.leaf)
			mat.set_shader_parameter("plant",key=="willow")
			mat.set_shader_parameter("base_tex",base.albedo_texture)
			mat.set_shader_parameter("normal_tex",base.normal_texture)
			mat.set_shader_parameter("orm",base.roughness_texture)
			mesh.surface_set_material(index,mat)
