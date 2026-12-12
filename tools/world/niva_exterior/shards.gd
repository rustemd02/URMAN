extends Node3D
# One transient draw call, a bounded number of tumbling fragments, world-space
# trajectories. Do not retain physics bodies or nodes after the burst settles.
var batch: MultiMeshInstance3D
var positions = PackedVector3Array()
var speeds = PackedVector3Array()
var spins = PackedVector3Array()
var sizes = PackedFloat32Array()
var elapsed = 0.
var floor_height = 0.
var rng = RandomNumberGenerator.new()

func _ready():
    set_process(false)

func burst(where: Vector3, normal: Vector3, speed: float, floor_y: float, glass: bool):
    if not is_inside_tree() or speed < 2.4: return
    if batch: batch.queue_free()
    batch = MultiMeshInstance3D.new()
    batch.top_level = true
    batch.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    add_child(batch)
    batch.global_position = where
    floor_height = floor_y-where.y+.012
    var m = MultiMesh.new()
    m.transform_format = MultiMesh.TRANSFORM_3D
    m.use_colors = true
    var st = SurfaceTool.new()
    st.begin(Mesh.PRIMITIVE_TRIANGLES)
    for v in [Vector3(-.48,-.5,0),Vector3(-.24,.55,.13),Vector3(.51,.21,0),
            Vector3(.51,.21,0),Vector3(.42,-.33,-.1),Vector3(-.48,-.5,0)]:
        st.add_vertex(v)
    st.generate_normals()
    var mat = StandardMaterial3D.new()
    mat.cull_mode = BaseMaterial3D.CULL_DISABLED
    mat.vertex_color_use_as_albedo = true
    mat.roughness = .18
    mat.metallic = .48
    st.set_material(mat)
    m.mesh = st.commit()
    m.instance_count = clampi(int(speed*(12 if glass else 4)),12,116)
    batch.multimesh = m
    elapsed = 0.
    positions.clear()
    speeds.clear()
    spins.clear()
    sizes.clear()
    rng.seed = int(speed*12403)
    var tangent = Vector3.UP.cross(normal).normalized()
    for i in m.instance_count:
        positions.append(tangent*rng.randf_range(-.21,.21)+Vector3.UP*rng.randf_range(-.1,.12))
        var v = tangent*rng.randf_range(-1.,1.)+normal*rng.randf_range(-.11,.63)+Vector3.UP*rng.randf_range(-.1,.84)
        speeds.append(v*(1.+speed*.32))
        spins.append(Vector3(rng.randf_range(-18,18),rng.randf_range(-15,15),rng.randf_range(-24,24)))
        sizes.append(rng.randf_range(.006,.044 if glass else .061))
        var color = Color("c2dfe5") if glass and i%4!=0 else Color("332e2a")
        if i%7==0: color = Color("7a191d")
        m.set_instance_color(i,color*rng.randf_range(.54,1.3))
    _process(.001)
    set_process(true)

func _process(dt):
    elapsed += dt
    if elapsed>3.0:
        batch.queue_free()
        batch = null
        set_process(false)
        return
    for i in positions.size():
        var v = speeds[i]
        v.y -= 9.81*dt
        var p = positions[i]+v*dt
        if p.y<floor_height:
            p.y = floor_height
            v = Vector3(v.x*.60,-v.y*.26,v.z*.60)
            if v.y<.2: v=Vector3.ZERO
        positions[i] = p
        speeds[i] = v
        var axes = Basis.from_euler(spins[i]*elapsed) if v.length_squared()>.01 else Basis(Vector3.RIGHT,PI*.5)
        var size = sizes[i]*(1.-smoothstep(2.2,3.,elapsed))
        batch.multimesh.set_instance_transform(i,Transform3D(axes.scaled(Vector3(size,size,size)),p))
