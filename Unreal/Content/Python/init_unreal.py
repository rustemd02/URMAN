"""Populate the first editor session from the project's portable Staging files."""
from pathlib import Path
import traceback

import unreal as ue

ROOT = "/Game/Dusk"
STAGE = Path(ue.Paths.convert_relative_path_to_full(ue.Paths.project_dir())) / "Staging"
LOOPS = {"tv_movie", "water_edge_ambience", "kara_urman_edge_ambience", "village_dread_layer", "KitchenTV", "tv_static"}
assets = ue.EditorAssetLibrary
tools = ue.AssetToolsHelpers.get_asset_tools()
graph = ue.MaterialEditingLibrary


def run(label, action):
    try:
        action()
    except Exception:
        ue.log_error("Urman Dusk / " + label + "\n" + traceback.format_exc())


def save(asset):
    if not assets.save_loaded_asset(asset, only_if_is_dirty=False):
        raise RuntimeError("Could not save " + asset.get_path_name())


def imported(file, directory, cls):
    target = directory + "/" + file.stem
    if assets.does_asset_exist(target):
        obj = assets.load_asset(target)
        if not isinstance(obj, cls):
            raise TypeError("Unexpected asset at " + target)
        return obj
    if not file.is_file():
        raise FileNotFoundError(file)
    task = ue.AssetImportTask()
    for key, value in dict(filename=str(file), destination_path=directory,
                           destination_name=file.stem, automated=True,
                           replace_existing=False, save=False).items():
        task.set_editor_property(key, value)
    if cls is ue.StaticMesh:
        options = ue.FbxImportUI()
        for key, value in dict(import_mesh=True, import_as_skeletal=False,
                               import_materials=False, import_textures=False,
                               mesh_type_to_import=ue.FBXImportType.FBXIT_STATIC_MESH).items():
            options.set_editor_property(key, value)
        data = options.get_editor_property("static_mesh_import_data")
        data.set_editor_property("combine_meshes", True)
        data.set_editor_property("auto_generate_collision", False)
        data.set_editor_property("convert_scene", True)
        task.set_editor_property("options", options)
    tools.import_asset_tasks([task])
    candidates = [obj for obj in task.get_objects() if isinstance(obj, cls)]
    if len(candidates) != 1:
        raise RuntimeError(f"{file}: expected one {cls.__name__}, got {len(candidates)}")
    obj = candidates[0]
    if obj.get_path_name().split(".")[0] != target:
        if not assets.rename_loaded_asset(obj, target):
            raise RuntimeError("Cannot assign package " + target)
    save(obj)
    return obj


def sound(file):
    wave = imported(file, ROOT + "/Sounds", ue.SoundWave)
    loop = file.stem in LOOPS
    if wave.get_editor_property("looping") != loop:
        wave.set_editor_property("looping", loop)
        save(wave)


def material(name, texture=None):
    target = ROOT + "/" + name
    if assets.does_asset_exist(target):
        return assets.load_asset(target)
    mat = tools.create_asset(name, ROOT, ue.Material, ue.MaterialFactoryNew())
    if not mat:
        raise RuntimeError("Cannot create " + target)

    def node(cls, x, y, **props):
        expr = graph.create_material_expression(mat, cls, x, y)
        for key, value in props.items():
            expr.set_editor_property(key, value)
        return expr

    def link(expr, prop):
        if not graph.connect_material_property(expr, "", prop):
            raise RuntimeError(f"Cannot connect {name} to {prop}")

    def wire(src, dest, pin):
        if not graph.connect_material_expressions(src, "", dest, pin):
            raise RuntimeError(f"Cannot connect {name} pin {pin}")

    def scalar(param, default, y):
        return node(ue.MaterialExpressionScalarParameter, -530, y,
                    parameter_name=param, default_value=default)

    mp = ue.MaterialProperty
    if texture:
        mat.set_editor_property("two_sided", True)
        sample = node(ue.MaterialExpressionTextureSample, -530, -130, texture=texture)
        link(sample, mp.MP_BASE_COLOR)
        link(scalar("Roughness", .84, 210), mp.MP_ROUGHNESS)
    else:
        water = name == "M_Water"
        color = ue.LinearColor(.009, .032, .046, 1.) if water else ue.LinearColor(1., 1., 1., 1.)
        tint = node(ue.MaterialExpressionVectorParameter, -530, -160,
                    parameter_name="Tint", default_value=color)
        if name == "M_Glow":
            mat.set_editor_property("shading_model", ue.MaterialShadingModel.MSM_UNLIT)
            mul = node(ue.MaterialExpressionMultiply, -240, -100)
            wire(tint, mul, "A")
            wire(scalar("Power", 1., 80), mul, "B")
            link(mul, mp.MP_EMISSIVE_COLOR)
        else:
            link(tint, mp.MP_BASE_COLOR)
            link(scalar("Roughness", .235 if water else .78, 70), mp.MP_ROUGHNESS)
        if water:
            # World-centimetre waves retain their wavelength across scaled planes.
            mat.set_editor_property("tangent_space_normal", False)
            pins = []
            for key in ("Coords", "Clock"):
                pin = ue.CustomInput()
                pin.set_editor_property("input_name", key)
                pins.append(pin)
            ripple = node(ue.MaterialExpressionCustom, -270, 350, inputs=pins,
                          output_type=ue.CustomMaterialOutputType.CMOT_FLOAT3,
                          code="""
float2 p = Coords.xy * .01;
float a = dot(p,float2(8.6,2.1))-Clock*4.5+sin(p.y*2.7-Clock*.92);
float b = dot(p,float2(16.1,-6.8))-Clock*6.3+sin(a*.42);
float c = dot(p,float2(3.4,5.7))-Clock*3.8;
float atten = .72+.22*sin(p.x*1.17-.39*p.y-Clock*.62);
return normalize(float3(atten*(.063*cos(a)+.045*cos(b)),.024*cos(c)-.023*cos(b),1));
""")
            wire(node(ue.MaterialExpressionWorldPosition, -670, 300), ripple, "Coords")
            wire(node(ue.MaterialExpressionTime, -670, 480), ripple, "Clock")
            link(ripple, mp.MP_NORMAL)
    graph.recompile_material(mat)
    save(mat)
    return mat


def model(name, image):
    texture = imported(STAGE / image, ROOT + "/Textures", ue.Texture2D)
    look = material("M_" + name, texture)
    mesh = imported(STAGE / (name + ".obj"), ROOT, ue.StaticMesh)
    changed = False
    for index in range(max(1, len(mesh.get_editor_property("static_materials")))):
        if mesh.get_material(index) != look:
            mesh.set_material(index, look)
            changed = True
    if changed:
        save(mesh)


def bootstrap():
    for folder in (ROOT, ROOT + "/Sounds", ROOT + "/Textures"):
        if not assets.does_directory_exist(folder):
            assets.make_directory(folder)
    for name in ("M_Surface", "M_Glow", "M_Water"):
        run(name, lambda: material(name))
    for kind, atlas in (("Bend","earth"), ("Timber","wood"), ("Veil","living"), ("Sky","living")):
        run(kind, lambda: surface(kind, atlas))
    run("Summer", lambda: surface("Summer", "Pine"))
    run("Garden", lambda: surface("Garden", "living"))
    run("Siding", lambda: surface("Siding", "House"))
    for plant in ("Phlox","Shrub","Grass","Steep","Low","Lantern"):
        run(plant, lambda: imported(STAGE / (plant + ".obj"), ROOT, ue.StaticMesh))
    for file in sorted((STAGE / "Sounds").glob("*.wav")):
        run(file.name, lambda: sound(file))
    for name, image in (("House", "House.jpg"), ("Pine", "Pine.png")):
        run(name, lambda: model(name, image))


def surface(kind, atlas):
    name = "M_" + kind
    target = ROOT + "/" + name
    if assets.does_asset_exist(target):
        if kind in ("Garden", "Summer", "Timber"):
            mat = assets.load_asset(target)
            if not mat.get_editor_property("used_with_instanced_static_meshes"):
                mat.set_editor_property("used_with_instanced_static_meshes", True)
                graph.recompile_material(mat)
                save(mat)
        return
    tex = imported(STAGE / ("House.jpg" if atlas=="House" else "Pine.png" if atlas == "Pine" else "dusk_" + atlas + ".png"), ROOT + "/Textures", ue.Texture2D)
    mat = tools.create_asset(name, ROOT, ue.Material, ue.MaterialFactoryNew())
    mat.set_editor_property("two_sided", True)
    if kind in ("Garden", "Summer", "Timber"):
        mat.set_editor_property("used_with_instanced_static_meshes", True)
    def node(cls, x, y, **kwargs):
        n = graph.create_material_expression(mat, cls, x, y)
        for k, v in kwargs.items():
            n.set_editor_property(k, v)
        return n

    sources = {
        "TexCoord": node(ue.MaterialExpressionTextureCoordinate, -1000, -600),
        "Atlas": node(ue.MaterialExpressionTextureObject, -1000, -400, texture=tex),
        "Pos": node(ue.MaterialExpressionWorldPosition, -1000, -200),
        "Origin": node(ue.MaterialExpressionObjectPositionWS, -1000, 0),
        "Clock": node(ue.MaterialExpressionTime, -1000, 200),
        "Tint": node(ue.MaterialExpressionVectorParameter, -1000, 400,
                     parameter_name="Tint", default_value=ue.LinearColor(1,1,1,1)),
    }
    if kind == "Bend":
        sources["ViewDir"] = node(ue.MaterialExpressionCameraVectorWS, -1000, 620)
    for i, key in enumerate(("Power","Seed","Shift","Fear","Presence","Span","TV")):
        sources[key] = node(ue.MaterialExpressionScalarParameter, -700, i*145,
                            parameter_name=key, default_value=1.)
    pins = []
    for key in sources:
        pin = ue.CustomInput()
        pin.set_editor_property("input_name", key)
        pins.append(pin)
    code = (Path(__file__).parent / (kind + ".hlsl")).read_text()
    expr = node(ue.MaterialExpressionCustom, -340, -240, inputs=pins,
                output_type=ue.CustomMaterialOutputType.CMOT_FLOAT4, code=code)
    for pin, src in sources.items():
        if not graph.connect_material_expressions(src, "", expr, pin):
            raise RuntimeError(pin)
    mp = ue.MaterialProperty
    for rgb, prop in ((True, mp.MP_EMISSIVE_COLOR if kind in ("Veil","Sky") else mp.MP_BASE_COLOR),
                      (False, mp.MP_ROUGHNESS)):
        mask = node(ue.MaterialExpressionComponentMask, -120, 0 if rgb else 200,
                    r=rgb, g=rgb, b=rgb, a=not rgb)
        if not graph.connect_material_expressions(expr,"",mask,"") or not graph.connect_material_property(mask,"",prop):
            raise RuntimeError("Material output " + kind)
    if kind == "Bend":
        # Distant sky fallback for reflections that leave screen space.
        sky = node(ue.MaterialExpressionCustom, -340, 540, inputs=pins,
                   output_type=ue.CustomMaterialOutputType.CMOT_FLOAT3,
                   code="#define DUSK_SKY_RETURN 1\n"+code+"\n#undef DUSK_SKY_RETURN")
        for pin, src in sources.items():
            if not graph.connect_material_expressions(src, "", sky, pin):
                raise RuntimeError(pin)
        if not graph.connect_material_property(sky, "", mp.MP_EMISSIVE_COLOR):
            raise RuntimeError("Puddle reflection")
    graph.recompile_material(mat)
    save(mat)


if "-game" not in ue.SystemLibrary.get_command_line().lower().split():
    bootstrap()
