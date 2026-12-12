# Export the selected Microsoft Rocketbox FBX sources for rocket_village.py.
# See game/assets/third_party/rocketbox/README.md for the two directory arguments.
extends SceneTree

var app: String
var base: String


func fbx(path):
    var doc=FBXDocument.new()
    var state=FBXState.new()
    state.handle_binary_image=0
    var error=doc.append_from_file(path,state)
    if error!=OK:
        print("FAILED ",path)
        return null
    return doc.generate_scene(state,30)

func material(path,key):
    var mat=StandardMaterial3D.new()
    var im=Image.load_from_file(path+key+"_color.tga")
    assert(im and not im.is_empty(),key)
    var tex=im.duplicate()
    var size=1536 if key.ends_with("_body") else 1024
    if tex.get_width()>size:tex.resize(size,size,Image.INTERPOLATE_LANCZOS)
    var result=tex.save_webp(app+"maps/"+key+".webp",true,.91)
    assert(result==OK)
    if not key.ends_with("opacity"):im.convert(Image.FORMAT_RGB8)
    mat.resource_name=key
    mat.albedo_texture=ImageTexture.create_from_image(im)
    mat.cull_mode=BaseMaterial3D.CULL_DISABLED
    mat.roughness=.76
    mat.metallic_specular=.22
    if key.ends_with("opacity"):
        mat.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR
        mat.alpha_scissor_threshold=.4
    return mat

func motion(scene,sk,clip,gender,lib):
    var files={"Idle":"idle","Walk":"walk","Talk":"gestic_talk","Sit":"sit_chair_idle"}
    var src=fbx(base+"Animations/all_animations_max_motextr_"+("xy" if clip=="Walk" else "static")+"/"+gender+"_"+files[clip]+"_neutral_01.max.fbx")
    var src_sk=src.find_children("*","Skeleton3D",true,false)[0]
    var mixer=src.find_children("*","AnimationPlayer",true,false)[0]
    var animation=mixer.get_animation(mixer.get_animation_list()[0]).duplicate()
    var scale=sk.get_bone_global_rest(0).origin.y/src_sk.get_bone_global_rest(0).origin.y
    if clip=="Sit":
        scale=sk.get_bone_global_rest(0).origin.y/.92
    for j in range(animation.get_track_count()-1,-1,-1):
        var path=animation.track_get_path(j)
        var bone=str(path.get_subname(0)) if path.get_subname_count() else ""
        var kind=animation.track_get_type(j)
        if bone=="" or sk.find_bone(bone)<0 or not (kind==Animation.TYPE_ROTATION_3D or (bone=="Bip01" and kind==Animation.TYPE_POSITION_3D)):
            animation.remove_track(j)
            continue
        animation.track_set_path(j,NodePath(str(scene.get_path_to(sk))+":"+bone))
        if kind==Animation.TYPE_POSITION_3D:
            var count=animation.track_get_key_count(j)
            var delta=animation.track_get_key_value(j,count-1)-animation.track_get_key_value(j,0)
            for k in count:
                var pos=animation.track_get_key_value(j,k)
                if clip=="Walk":pos.z-=delta.z*animation.track_get_key_time(j,k)/animation.length
                animation.track_set_key_value(j,k,pos*scale)
    src.free()
    animation.loop_mode=Animation.LOOP_LINEAR if clip in ["Idle","Walk"] else Animation.LOOP_NONE
    print(clip," ",animation.get_track_count()," ",animation.length)
    lib.add_animation(clip,animation)

func prepare(person):
    var dir=base+"Avatars/"+("Children/" if "_Child_" in person else "Adults/")+person+"/"
    var scene=fbx(dir+"Export/"+person+"_facial.fbx")
    root.add_child(scene)
    var sk=scene.find_children("*","Skeleton3D",true,false)[0]
    print("SKELETON ",person," ",sk.get_bone_count())
    for mesh in scene.find_children("*","MeshInstance3D",true,false):
        print("SHAPES ",mesh.get_blend_shape_count())
        for j in mesh.mesh.get_surface_count():
            var key=mesh.mesh.surface_get_material(j).resource_name
            print("MATERIAL ",key)
            mesh.mesh.surface_set_material(j,material(dir+"Textures/",key))
    for player in scene.find_children("*","AnimationPlayer",true,false):player.free()
    var player=AnimationPlayer.new()
    scene.add_child(player)
    player.owner=scene
    var lib=AnimationLibrary.new()
    player.add_animation_library("",lib)
    for clip in ["Idle","Walk","Talk","Sit"]:motion(scene,sk,clip,"m" if person.begins_with("Male") else "f",lib)
    var doc=GLTFDocument.new()
    var state=GLTFState.new()
    doc.image_format="PNG"
    var status=doc.append_from_scene(scene,state)
    print("SCENE ",person," ",status)
    if status==OK:print("EXPORT ",person," ",doc.write_to_filesystem(state,app+"source/"+person+".glb"))
    scene.free()

func _initialize():
    go.call_deferred()

func go():
    var args=OS.get_cmdline_user_args()
    if args.size()!=2 or not args[0].is_absolute_path() or not args[1].is_absolute_path():
        printerr("Expected absolute paths to Rocketbox Assets and the working directory")
        quit(2)
        return
    base=args[0].trim_suffix("/")+"/"
    app=args[1].trim_suffix("/")+"/"
    for folder in ["maps","source"]:
        if DirAccess.make_dir_recursive_absolute(app+folder)!=OK:
            quit(1)
            return
    for person in ["Female_Adult_07","Female_Adult_08","Female_Adult_09","Female_Adult_14",
                   "Female_Adult_15","Male_Adult_02","Male_Adult_03","Male_Adult_05","Male_Adult_07",
                   "Male_Adult_10","Male_Adult_15","Female_Child_01","Male_Child_01"]:
        prepare(person)
    quit()
