"""Bake a source-only Shurale surface pass from the frozen v6 body.

Run with the pinned Blender 4.5.12:
    Blender --background shurale-character-look-v6-input.blend \
        --python bake-shurale-surface-v1.py

The input blend is a frozen copy. This script writes its outputs beside itself
and does not alter the source v6 project, mesh, rig, or shape keys.
"""

from __future__ import annotations

import hashlib
import json
from pathlib import Path

import bpy
from mathutils import Vector


EXPECTED_BLENDER_VERSION = "4.5.12 LTS"
EXPECTED_INPUT_SHA256 = "8c49565c415b416ca962259da7f8f43e617835ee746a91abade95fe2d56ef9f2"
EXPECTED_CONCEPT_SHA256 = "edc0ea02d013c8a4f42eac20ac74461d8e5f13d079c91646f35193d4ab3e59b7"
BODY_NAME = "ShuraleCharacterBodyV6"
RIG_OBJECT_NAME = "ShuraleCharacterRigV6"
REGION_ATTRIBUTE = "ShuraleSurfaceRegionsBakeOnly"
HAND_ATTRIBUTE = "ShuraleSurfaceHandsBakeOnly"
ALBEDO_SIZE = 2048
NORMAL_SIZE = 2048
AO_SIZE = 1024


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def make_node(tree: bpy.types.NodeTree, kind: str, name: str, location: tuple[int, int]) -> bpy.types.Node:
    node = tree.nodes.new(kind)
    node.name = name
    node.label = name
    node.location = location
    return node


def set_socket(node: bpy.types.Node, name: str, value) -> None:
    socket = node.inputs.get(name)
    if socket is None:
        raise KeyError(f"{node.bl_idname} has no input named {name!r}")
    socket.default_value = value


def math_node(tree, operation: str, name: str, location, a=None, b=None):
    node = make_node(tree, "ShaderNodeMath", name, location)
    node.operation = operation
    if a is not None:
        node.inputs[0].default_value = a
    if b is not None:
        node.inputs[1].default_value = b
    return node


def ramp(tree, name, location, stops):
    node = make_node(tree, "ShaderNodeValToRGB", name, location)
    elements = node.color_ramp.elements
    elements[0].position = stops[0][0]
    elements[0].color = stops[0][1]
    elements[1].position = stops[-1][0]
    elements[1].color = stops[-1][1]
    for position, color in stops[1:-1]:
        item = elements.new(position)
        item.color = color
    node.color_ramp.interpolation = "EASE"
    return node


def color_attribute(body: bpy.types.Object) -> dict:
    if body.vertex_groups.get("head") is None or body.vertex_groups.get("neck_01") is None:
        raise RuntimeError("Frozen v6 body is missing the expected head/neck weight groups")
    arm_groups = [
        group for group in body.vertex_groups
        if group.name in {"upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r"}
    ]
    hand_groups = [
        group for group in body.vertex_groups
        if group.name in {"hand_l", "hand_r"}
        or group.name.startswith(("thumb_", "index_", "middle_", "ring_", "pinky_"))
        and group.name[-1:] in {"l", "r"}
    ]
    if not arm_groups or not hand_groups:
        raise RuntimeError("Frozen v6 body is missing expected arm/hand weight groups")
    by_vertex = [dict() for _ in body.data.vertices]
    for vertex in body.data.vertices:
        weights = by_vertex[vertex.index]
        for assignment in vertex.groups:
            weights[assignment.group] = assignment.weight

    groups = {group.name: group.index for group in body.vertex_groups}
    attr = body.data.color_attributes.new(
        name=REGION_ATTRIBUTE,
        type="FLOAT_COLOR",
        domain="POINT",
    )
    hand_attr = body.data.color_attributes.new(
        name=HAND_ATTRIBUTE,
        type="FLOAT_COLOR",
        domain="POINT",
    )
    for vertex in body.data.vertices:
        weights = by_vertex[vertex.index]
        head = weights.get(groups["head"], 0.0)
        neck = weights.get(groups["neck_01"], 0.0)
        arms = max((weights.get(group.index, 0.0) for group in arm_groups), default=0.0)
        hands = max((weights.get(group.index, 0.0) for group in hand_groups), default=0.0)
        attr.data[vertex.index].color = (head, neck, arms, 1.0)
        hand_attr.data[vertex.index].color = (hands, hands, hands, 1.0)
    return {
        "regionAttribute": REGION_ATTRIBUTE,
        "handAttribute": HAND_ATTRIBUTE,
        "domain": "POINT",
        "type": "FLOAT_COLOR",
        "channels": {
            "regions.R": "native head vertex group",
            "regions.G": "native neck_01 vertex group",
            "regions.B": "native clavicle/scapula/upperarm/lowerarm vertex groups",
            "hands.RGB": "native hand and finger vertex groups",
        },
        "removedAfterBake": True,
    }


def make_procedural_surface(body: bpy.types.Object) -> bpy.types.Material:
    material = bpy.data.materials.new("Shurale | weathered wood, aged skin and tendons | bake source")
    material.use_nodes = True
    material.diffuse_color = (0.080, 0.060, 0.042, 1.0)
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    nodes.clear()

    tex = make_node(material.node_tree, "ShaderNodeTexCoord", "Stable generated coordinates", (-1250, 180))
    regions = make_node(material.node_tree, "ShaderNodeVertexColor", "Native head neck and arm weights", (-1250, -140))
    regions.layer_name = REGION_ATTRIBUTE
    split = make_node(material.node_tree, "ShaderNodeSeparateColor", "Head / neck / arms", (-1040, -140))
    split.mode = "RGB"
    links.new(regions.outputs["Color"], split.inputs["Color"])
    head = split.outputs["Red"]
    neck = split.outputs["Green"]
    arms = split.outputs["Blue"]

    hands_attr = make_node(material.node_tree, "ShaderNodeVertexColor", "Native hand and finger weights", (-1250, -360))
    hands_attr.layer_name = HAND_ATTRIBUTE
    hands_bw = make_node(material.node_tree, "ShaderNodeRGBToBW", "Hand-region mask", (-1040, -360))
    links.new(hands_attr.outputs["Color"], hands_bw.inputs["Color"])
    hands = hands_bw.outputs["Val"]

    # A broad, low-frequency base keeps the wood from reading as a single
    # flat color. The previous distance-to-edge mask left polygon-like outlines
    # on the shoulders, so bark now comes from elongated, warped noise instead.
    broad = make_node(material.node_tree, "ShaderNodeTexNoise", "Broad weathered wood variation", (-1040, 380))
    broad.inputs["Scale"].default_value = 3.0
    broad.inputs["Detail"].default_value = 3.0
    broad.inputs["Roughness"].default_value = 0.68
    broad.inputs["Distortion"].default_value = 0.35
    links.new(tex.outputs["Generated"], broad.inputs["Vector"])
    wood_color = ramp(material.node_tree, "Deep charred umber through worn heartwood", (-800, 370), [
        (0.18, (0.009, 0.005, 0.003, 1.0)),
        (0.42, (0.027, 0.014, 0.007, 1.0)),
        (0.66, (0.070, 0.039, 0.019, 1.0)),
        (0.86, (0.125, 0.078, 0.038, 1.0)),
    ])
    links.new(broad.outputs["Fac"], wood_color.inputs["Fac"])

    # Slow distortion bends long growth fibers without introducing cell borders.
    # Generated coordinates are stretched vertically, keeping fibers long across
    # torso and limbs while their warped edges remain irregular.
    object_coords = make_node(material.node_tree, "ShaderNodeTexCoord", "Native object-space surface coordinates", (-1250, 120))
    wood_warp = make_node(material.node_tree, "ShaderNodeTexNoise", "Slow organic fiber warp", (-1040, 80))
    wood_warp.inputs["Scale"].default_value = 2.4
    wood_warp.inputs["Detail"].default_value = 2.0
    wood_warp.inputs["Roughness"].default_value = 0.7
    wood_warp.inputs["Distortion"].default_value = 0.45
    links.new(object_coords.outputs["Object"], wood_warp.inputs["Vector"])
    warp_center = make_node(material.node_tree, "ShaderNodeVectorMath", "Center fiber warp", (-820, 80))
    warp_center.operation = "SUBTRACT"
    warp_center.inputs[1].default_value = (0.5, 0.5, 0.5)
    links.new(wood_warp.outputs["Color"], warp_center.inputs[0])
    warp_scale = make_node(material.node_tree, "ShaderNodeVectorMath", "Bend fibers gently", (-620, 80))
    warp_scale.operation = "SCALE"
    warp_scale.inputs["Scale"].default_value = 0.08
    links.new(warp_center.outputs["Vector"], warp_scale.inputs[0])
    fiber_coords = make_node(material.node_tree, "ShaderNodeVectorMath", "Elongated object-space fibers", (-400, 80))
    fiber_coords.operation = "MULTIPLY"
    fiber_coords.inputs[1].default_value = (19.0, 24.0, 4.0)
    links.new(object_coords.outputs["Object"], fiber_coords.inputs[0])
    warped_fibers = make_node(material.node_tree, "ShaderNodeVectorMath", "Warped growth fibers", (-180, 80))
    warped_fibers.operation = "ADD"
    links.new(fiber_coords.outputs["Vector"], warped_fibers.inputs[0])
    links.new(warp_scale.outputs["Vector"], warped_fibers.inputs[1])
    fibers = make_node(material.node_tree, "ShaderNodeTexNoise", "Long broken bark fibers", (40, 80))
    fibers.inputs["Scale"].default_value = 1.0
    fibers.inputs["Detail"].default_value = 2.5
    fibers.inputs["Roughness"].default_value = 0.68
    fibers.inputs["Distortion"].default_value = 0.75
    links.new(warped_fibers.outputs["Vector"], fibers.inputs["Vector"])
    fiber_color = ramp(material.node_tree, "Dark fibers with restrained worn ridges", (260, 80), [
        (0.24, (0.010, 0.005, 0.003, 1.0)),
        (0.45, (0.026, 0.013, 0.006, 1.0)),
        (0.58, (0.061, 0.033, 0.015, 1.0)),
        (0.76, (0.120, 0.072, 0.033, 1.0)),
    ])
    links.new(fibers.outputs["Fac"], fiber_color.inputs["Fac"])
    wood_grain = make_node(material.node_tree, "ShaderNodeMixRGB", "Layer irregular fibers over broad wood", (480, 330))
    wood_grain.inputs["Fac"].default_value = 0.30
    links.new(wood_color.outputs["Color"], wood_grain.inputs["Color1"])
    links.new(fiber_color.outputs["Color"], wood_grain.inputs["Color2"])

    # The face remains a distinct aged skin tone, with shallow lines limited to
    # the forehead. Coordinates are object-space so the wrinkle width is tied
    # to the authored head proportions, not the whole UV island layout.
    face_noise = make_node(material.node_tree, "ShaderNodeTexNoise", "Aged face clouding", (-1040, -420))
    face_noise.inputs["Scale"].default_value = 16.0
    face_noise.inputs["Detail"].default_value = 3.0
    face_noise.inputs["Roughness"].default_value = 0.62
    face_noise.inputs["Distortion"].default_value = 0.35
    links.new(object_coords.outputs["Object"], face_noise.inputs["Vector"])
    face_color = ramp(material.node_tree, "Aged ash-brown face", (-800, -400), [
        (0.18, (0.018, 0.012, 0.009, 1.0)),
        (0.46, (0.050, 0.031, 0.019, 1.0)),
        (0.72, (0.105, 0.068, 0.041, 1.0)),
        (0.88, (0.145, 0.098, 0.063, 1.0)),
    ])
    links.new(face_noise.outputs["Fac"], face_color.inputs["Fac"])
    separate = make_node(material.node_tree, "ShaderNodeSeparateXYZ", "Native face direction and height", (-1040, -680))
    links.new(object_coords.outputs["Object"], separate.inputs["Vector"])
    front_mask = ramp(material.node_tree, "Frontal plane only", (-800, -660), [
        (-0.30, (1.0, 1.0, 1.0, 1.0)),
        (-0.12, (1.0, 1.0, 1.0, 1.0)),
        (0.04, (0.0, 0.0, 0.0, 1.0)),
    ])
    links.new(separate.outputs["Y"], front_mask.inputs["Fac"])
    forehead_mask = ramp(material.node_tree, "Forehead height band", (-800, -850), [
        (1.52, (0.0, 0.0, 0.0, 1.0)),
        (1.55, (1.0, 1.0, 1.0, 1.0)),
        (1.64, (1.0, 1.0, 1.0, 1.0)),
        (1.66, (0.0, 0.0, 0.0, 1.0)),
    ])
    links.new(separate.outputs["Z"], forehead_mask.inputs["Fac"])
    face_front = math_node(material.node_tree, "MULTIPLY", "Front plane × forehead height", (-560, -670))
    links.new(front_mask.outputs["Color"], face_front.inputs[0])
    links.new(forehead_mask.outputs["Color"], face_front.inputs[1])
    face_crease_mask = math_node(material.node_tree, "MULTIPLY", "Creases restricted to head weights", (-360, -670))
    links.new(face_front.outputs[0], face_crease_mask.inputs[0])
    links.new(head, face_crease_mask.inputs[1])
    wrinkle = make_node(material.node_tree, "ShaderNodeTexWave", "Broken horizontal forehead creases", (-560, -920))
    wrinkle.wave_type = "BANDS"
    wrinkle.bands_direction = "Z"
    wrinkle.inputs["Scale"].default_value = 27.0
    wrinkle.inputs["Distortion"].default_value = 1.8
    wrinkle.inputs["Detail"].default_value = 2.0
    wrinkle.inputs["Detail Scale"].default_value = 1.3
    links.new(object_coords.outputs["Object"], wrinkle.inputs["Vector"])
    wrinkle_line = ramp(material.node_tree, "Soft narrow wrinkle ridges", (-320, -900), [
        (0.45, (0.0, 0.0, 0.0, 1.0)),
        (0.50, (0.72, 0.72, 0.72, 1.0)),
        (0.55, (0.0, 0.0, 0.0, 1.0)),
    ])
    links.new(wrinkle.outputs["Fac"], wrinkle_line.inputs["Fac"])
    wrinkle_amount = math_node(material.node_tree, "MULTIPLY", "Crease contrast by face region", (-80, -720))
    links.new(wrinkle_line.outputs["Color"], wrinkle_amount.inputs[0])
    links.new(face_crease_mask.outputs[0], wrinkle_amount.inputs[1])
    darken_wrinkles = make_node(material.node_tree, "ShaderNodeMixRGB", "Darken shallow face creases", (140, -400))
    links.new(wrinkle_amount.outputs[0], darken_wrinkles.inputs["Fac"])
    links.new(face_color.outputs["Color"], darken_wrinkles.inputs["Color1"])
    darken_wrinkles.inputs["Color2"].default_value = (0.018, 0.010, 0.006, 1.0)
    body_surface = make_node(material.node_tree, "ShaderNodeMixRGB", "Face skin over weathered wood", (760, 300))
    links.new(head, body_surface.inputs["Fac"])
    links.new(wood_grain.outputs["Color"], body_surface.inputs["Color1"])
    links.new(darken_wrinkles.outputs["Color"], body_surface.inputs["Color2"])

    # Tendon grain runs up the neck; fine hand variation stays restrained.
    neck_wave = make_node(material.node_tree, "ShaderNodeTexWave", "Long neck tendon lines", (-560, -1160))
    neck_wave.wave_type = "BANDS"
    neck_wave.bands_direction = "X"
    neck_wave.inputs["Scale"].default_value = 11.0
    neck_wave.inputs["Distortion"].default_value = 3.0
    neck_wave.inputs["Detail"].default_value = 2.0
    links.new(object_coords.outputs["Object"], neck_wave.inputs["Vector"])
    neck_line = ramp(material.node_tree, "Soft paired tendon grooves", (-320, -1140), [
        (0.38, (0.0, 0.0, 0.0, 1.0)),
        (0.49, (0.65, 0.65, 0.65, 1.0)),
        (0.61, (0.0, 0.0, 0.0, 1.0)),
    ])
    links.new(neck_wave.outputs["Fac"], neck_line.inputs["Fac"])
    neck_height = math_node(material.node_tree, "MULTIPLY", "Tendon lines by native neck weights", (-80, -1120))
    links.new(neck_line.outputs["Color"], neck_height.inputs[0])
    links.new(neck, neck_height.inputs[1])
    hand_noise = make_node(material.node_tree, "ShaderNodeTexNoise", "Fine hand grain", (-560, -1380))
    hand_noise.inputs["Scale"].default_value = 25.0
    hand_noise.inputs["Detail"].default_value = 2.0
    hand_noise.inputs["Roughness"].default_value = 0.65
    links.new(object_coords.outputs["Object"], hand_noise.inputs["Vector"])
    hand_height = math_node(material.node_tree, "MULTIPLY", "Hand relief by native finger weights", (-320, -1360))
    links.new(hand_noise.outputs["Fac"], hand_height.inputs[0])
    links.new(hands, hand_height.inputs[1])
    wood_height = math_node(material.node_tree, "MULTIPLY", "Broken wood fibers on body", (480, -20), 0.0, 0.7)
    links.new(fibers.outputs["Fac"], wood_height.inputs[0])
    neck_height_scaled = math_node(material.node_tree, "MULTIPLY", "Shallow neck tendon relief", (140, -1100), 0.0, 0.55)
    links.new(neck_height.outputs[0], neck_height_scaled.inputs[0])
    forehead_height = math_node(material.node_tree, "MULTIPLY", "Shallow forehead relief", (140, -900), 0.0, 0.45)
    links.new(wrinkle_line.outputs["Color"], forehead_height.inputs[0])
    forehead_relief_masked = math_node(material.node_tree, "MULTIPLY", "Forehead relief by head region", (360, -860))
    links.new(forehead_height.outputs[0], forehead_relief_masked.inputs[0])
    links.new(face_crease_mask.outputs[0], forehead_relief_masked.inputs[1])
    hand_height_scaled = math_node(material.node_tree, "MULTIPLY", "Shallow hand relief", (140, -1340), 0.0, 0.45)
    links.new(hand_height.outputs[0], hand_height_scaled.inputs[0])
    sum_a = math_node(material.node_tree, "ADD", "Wood fibers and neck tendons", (700, -100))
    links.new(wood_height.outputs[0], sum_a.inputs[0])
    links.new(neck_height_scaled.outputs[0], sum_a.inputs[1])
    sum_b = math_node(material.node_tree, "ADD", "Add forehead creases", (900, -100))
    links.new(sum_a.outputs[0], sum_b.inputs[0])
    links.new(forehead_relief_masked.outputs[0], sum_b.inputs[1])
    sum_c = math_node(material.node_tree, "ADD", "Add hand grain", (1100, -100))
    links.new(sum_b.outputs[0], sum_c.inputs[0])
    links.new(hand_height_scaled.outputs[0], sum_c.inputs[1])

    shader = make_node(material.node_tree, "ShaderNodeBsdfPrincipled", "Temporary bake shader", (1100, 180))
    shader.inputs["Roughness"].default_value = 0.74
    shader.inputs["Metallic"].default_value = 0.0
    bump = make_node(material.node_tree, "ShaderNodeBump", "Baked shallow organic relief", (1120, -400))
    bump.inputs["Strength"].default_value = 0.42
    bump.inputs["Distance"].default_value = 0.012
    links.new(sum_c.outputs[0], bump.inputs["Height"])
    links.new(bump.outputs["Normal"], shader.inputs["Normal"])
    links.new(body_surface.outputs["Color"], shader.inputs["Base Color"])
    output = make_node(material.node_tree, "ShaderNodeOutputMaterial", "Temporary material output", (1360, 180))
    links.new(shader.outputs["BSDF"], output.inputs["Surface"])
    return material

def set_bake_target(material: bpy.types.Material, image: bpy.types.Image) -> None:
    nodes = material.node_tree.nodes
    for node in nodes:
        node.select = False
    target = nodes.new("ShaderNodeTexImage")
    target.name = f"BakeTarget_{image.name}"
    target.label = "Temporary UV bake target"
    target.image = image
    target.select = True
    nodes.active = target


def save_image(image: bpy.types.Image, path: Path) -> None:
    image.filepath_raw = str(path)
    image.file_format = "PNG"
    image.save()
    image.pack()


def bake_maps(body: bpy.types.Object, rig: bpy.types.Object, out_dir: Path) -> dict:
    if not body.data.uv_layers or body.data.uv_layers.active is None:
        raise RuntimeError("The frozen v6 body has no active UV map")
    if body.data.uv_layers.active.name != "UVMap":
        raise RuntimeError(f"Unexpected active UV map: {body.data.uv_layers.active.name}")
    if len(body.data.materials) < 2:
        raise RuntimeError("Expected separate body and eye material slots in the frozen v6 source")

    scene = bpy.context.scene
    previous_engine = scene.render.engine
    previous_pose_position = rig.data.pose_position
    rig.data.pose_position = "REST"
    bpy.context.view_layer.update()
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 12
    scene.render.bake.use_clear = True
    scene.render.bake.normal_space = "TANGENT"
    scene.render.bake.normal_r = "POS_X"
    scene.render.bake.normal_g = "POS_Y"
    scene.render.bake.normal_b = "POS_Z"
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.context.view_layer.objects.active = body

    materials = [material for material in body.data.materials if material is not None]
    outputs = {}
    try:
        maps = (
            ("albedo", "shurale-surface-v1-albedo-2k.png", ALBEDO_SIZE, "sRGB", "DIFFUSE", {"COLOR"}),
            ("normal", "shurale-surface-v1-normal-tangent-2k.png", NORMAL_SIZE, "Non-Color", "NORMAL", None),
            ("ao", "shurale-surface-v1-ao-1k.png", AO_SIZE, "Non-Color", "AO", None),
        )
        for key, filename, size, color_space, bake_type, pass_filter in maps:
            image = bpy.data.images.new(
                f"Shurale_SurfaceV1_{key.upper()}",
                width=size,
                height=size,
                alpha=False,
                float_buffer=False,
            )
            image.colorspace_settings.name = color_space
            for material in materials:
                set_bake_target(material, image)
            scene.cycles.samples = 32 if key == "ao" else 1
            kwargs = {"type": bake_type, "margin": 12, "use_clear": True}
            if pass_filter is not None:
                kwargs["pass_filter"] = pass_filter
            bpy.ops.object.bake(**kwargs)
            path = out_dir / filename
            save_image(image, path)
            outputs[key] = {
                "file": filename,
                "sizePx": [size, size],
                "colorSpace": color_space,
                "sha256": sha256(path),
            }
        for material in materials:
            for node in list(material.node_tree.nodes):
                if node.name.startswith("BakeTarget_"):
                    material.node_tree.nodes.remove(node)
    finally:
        rig.data.pose_position = previous_pose_position
        scene.render.engine = previous_engine
        bpy.context.view_layer.update()

    return outputs


def make_gltf_occlusion_group() -> bpy.types.NodeTree:
    name = "glTF Material Output"
    group = bpy.data.node_groups.get(name)
    if group is None:
        group = bpy.data.node_groups.new(name, "ShaderNodeTree")
        group.interface.new_socket("Occlusion", socket_type="NodeSocketFloat")
        thickness = group.interface.new_socket("Thickness", socket_type="NodeSocketFloat")
        thickness.default_value = 0.0
        group.nodes.new("NodeGroupOutput")
        group_input = group.nodes.new("NodeGroupInput")
        group_input.location = (-200, 0)
    return group


def finalize_gltf_material(body: bpy.types.Object, images: dict[str, bpy.types.Image]) -> None:
    material = bpy.data.materials.new("Shurale | weathered wood and aged skin | surface v1")
    material.use_nodes = True
    material.diffuse_color = (0.09, 0.063, 0.041, 1.0)
    material["albedo_texture"] = images["albedo"].name
    material["normal_texture"] = images["normal"].name
    material["occlusion_texture"] = images["ao"].name
    material["mask_semantics"] = "glTF grayscale ambient occlusion; cavities dark, exposed surfaces light"
    material["normal_map_semantics"] = "Tangent space, +Y green channel, POS_X/POS_Y/POS_Z bake swizzle; no channel flip"
    material["bake_source"] = "v6 stable UVMap; generated procedural growth, face weathering, neck tendon and hand relief"

    nodes = material.node_tree.nodes
    links = material.node_tree.links
    nodes.clear()
    output = make_node(material.node_tree, "ShaderNodeOutputMaterial", "Material Output", (620, 100))
    shader = make_node(material.node_tree, "ShaderNodeBsdfPrincipled", "glTF metallic-roughness surface", (360, 100))
    set_socket(shader, "Roughness", 0.82)
    set_socket(shader, "Metallic", 0.0)
    set_socket(shader, "Specular IOR Level", 0.24)

    albedo = make_node(material.node_tree, "ShaderNodeTexImage", "Albedo sRGB 2K", (-440, 260))
    albedo.image = images["albedo"]
    albedo.interpolation = "Linear"
    links.new(albedo.outputs["Color"], shader.inputs["Base Color"])

    normal_image = make_node(material.node_tree, "ShaderNodeTexImage", "Tangent normal Non-Color 2K", (-440, 40))
    normal_image.image = images["normal"]
    normal_image.interpolation = "Linear"
    normal_image.image.colorspace_settings.name = "Non-Color"
    normal = make_node(material.node_tree, "ShaderNodeNormalMap", "Tangent space normal (+Y)", (-160, 40))
    normal.space = "TANGENT"
    normal.uv_map = "UVMap"
    normal.inputs["Strength"].default_value = 1.0
    links.new(normal_image.outputs["Color"], normal.inputs["Color"])
    links.new(normal.outputs["Normal"], shader.inputs["Normal"])

    ao_image = make_node(material.node_tree, "ShaderNodeTexImage", "glTF occlusion Non-Color 1K", (-440, -200))
    ao_image.image = images["ao"]
    ao_image.interpolation = "Linear"
    ao_image.image.colorspace_settings.name = "Non-Color"
    settings = make_node(material.node_tree, "ShaderNodeGroup", "glTF Material Output | Occlusion", (-140, -200))
    settings.node_tree = make_gltf_occlusion_group()
    links.new(ao_image.outputs["Color"], settings.inputs["Occlusion"])
    links.new(shader.outputs["BSDF"], output.inputs["Surface"])

    if not body.data.materials:
        raise RuntimeError("The frozen body lost its material slots")
    body.data.materials[0] = material
    region_attr = body.data.color_attributes.get(REGION_ATTRIBUTE)
    if region_attr is None:
        raise RuntimeError("Bake-only region attribute was lost before material finalization")
    body.data.color_attributes.remove(region_attr)
    hand_attr = body.data.color_attributes.get(HAND_ATTRIBUTE)
    if hand_attr is None:
        raise RuntimeError("Bake-only hand attribute was lost before material finalization")
    body.data.color_attributes.remove(hand_attr)
    for stale_material in list(bpy.data.materials):
        if stale_material.name.endswith("| bake source") and stale_material.users == 0:
            bpy.data.materials.remove(stale_material)
    bpy.context.view_layer.update()


def render_previews(out_dir: Path) -> list[str]:
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 48
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.render.film_transparent = False
    camera = scene.camera
    if camera is None:
        raise RuntimeError("Frozen v6 scene is missing its studio camera")

    targets = [
        ("overview", (0.0, -7.0, 1.18), (0.0, -0.04, 1.18), 3.15),
        ("face", (1.4, -5.5, 2.55), (0.0, -0.38, 1.82), 1.58),
        ("hands", (0.0, -3.4, 2.25), (0.06, -0.42, 1.72), 0.90),
    ]
    names = []
    for suffix, location, target, scale in targets:
        camera.data.ortho_scale = scale
        camera.location = location
        camera.rotation_euler = (Vector(target) - camera.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(out_dir / f"shurale-surface-v1-{suffix}.png")
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)
        names.append(Path(scene.render.filepath).name)
    return names


def main() -> None:
    if bpy.app.version_string != EXPECTED_BLENDER_VERSION:
        raise RuntimeError(f"Expected Blender {EXPECTED_BLENDER_VERSION}, got {bpy.app.version_string}")
    out_dir = Path(__file__).resolve().parent
    source_path = Path(bpy.data.filepath).resolve()
    if source_path.name != "shurale-character-look-v6-input.blend":
        raise RuntimeError(f"Expected the copied v6 input blend, got {source_path}")
    input_hash = sha256(source_path)
    if input_hash != EXPECTED_INPUT_SHA256:
        raise RuntimeError(f"Frozen v6 input SHA mismatch: {input_hash}")
    concept_path = out_dir.parent / "shurale-concepts" / "modern-horror-anatomy-v1.png"
    if not concept_path.is_file() or sha256(concept_path) != EXPECTED_CONCEPT_SHA256:
        raise RuntimeError("The named internal concept reference is missing or changed")
    body = bpy.data.objects.get(BODY_NAME)
    rig = body.parent if body is not None else None
    if body is None or rig is None or rig.type != "ARMATURE" or rig.name != RIG_OBJECT_NAME:
        raise RuntimeError("Frozen v6 source does not contain the expected body and native rig")
    if len(body.data.vertices) != 19158 or len(body.data.polygons) != 18486:
        raise RuntimeError("Frozen v6 visible mesh topology changed; refusing to bake against a new input")

    regions = color_attribute(body)
    source_material = make_procedural_surface(body)
    body.data.materials[0] = source_material
    textures = bake_maps(body, rig, out_dir)
    images = {
        key: bpy.data.images.load(str(out_dir / data["file"]), check_existing=False)
        for key, data in textures.items()
    }
    for image in images.values():
        image.pack()
    finalize_gltf_material(body, images)

    previews = render_previews(out_dir)
    blend_path = out_dir / "shurale-surface-v1.blend"
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path))
    outputs = [textures[key]["file"] for key in ("albedo", "normal", "ao")] + previews + [blend_path.name]
    manifest = {
        "candidateStatus": "source-only material pass for review; not runtime promotion or final art acceptance",
        "blenderVersion": bpy.app.version_string,
        "source": {
            "inputBlend": source_path.name,
            "inputBlendSHA256": input_hash,
            "geometryOrRigModified": False,
            "bodyObject": BODY_NAME,
            "rigObject": rig.name,
            "nativeRigData": rig.data.name,
            "uvMap": body.data.uv_layers.active.name,
            "vertexCount": len(body.data.vertices),
            "polygonCount": len(body.data.polygons),
            "conceptReference": str(concept_path.relative_to(out_dir.parents[4])),
            "conceptSHA256": EXPECTED_CONCEPT_SHA256,
            "referencePixelsCopied": False,
        },
        "method": {
            "description": "Procedural surface authoring on the frozen low mesh; all procedural color and bump are baked to UV textures. No highpoly or runtime geometry added.",
            "regionMasks": regions,
            "bakePose": "native armature rest pose; original stored working-pose state restored before preview and save",
            "normalConvention": "Tangent space, POS_X/POS_Y/POS_Z swizzle; +Y green channel; no normal channel flip",
            "gltfOcclusionPath": "image red channel -> glTF Material Output group Occlusion input; grayscale cavities dark, exposed surfaces light",
            "finalShader": "sRGB albedo -> Principled Base Color; Non-Color tangent normal -> NormalMap(TANGENT,+Y) -> Principled Normal; Non-Color AO -> glTF Material Output.Occlusion",
        },
        "textures": textures,
        "previews": previews,
        "outputs": outputs,
        "runtimePromotion": False,
        "artAcceptance": "pending independent/root review; material appearance in previews only",
    }
    for filename in outputs:
        path = out_dir / filename
        if not path.is_file():
            raise RuntimeError(f"Declared output does not exist: {filename}")
    manifest["outputSHA256"] = {filename: sha256(out_dir / filename) for filename in outputs}
    manifest_path = out_dir / "manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Surface bake complete: {len(outputs)} outputs in {out_dir}")


if __name__ == "__main__":
    main()
