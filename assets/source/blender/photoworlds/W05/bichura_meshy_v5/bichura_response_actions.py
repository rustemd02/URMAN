"""Bake the measured W05 right-hand cup response; no export or mesh changes.

All points are Blender Z-up, in the same scene space as BichuraRig. The caller
owns route clearance, grip-socket calibration and the sole GLB export. Returned
clips contain object root motion and visual pose keys, with no live IK dependency.
"""

import math

from mathutils import Matrix, Vector


_DURATIONS = {"enter": 72, "take": 36, "carry": 96, "place": 36,
              "leave": 72, "idle": 48}


def _smooth(value):
    value = min(1.0, max(0.0, value))
    return value * value * (3.0 - 2.0 * value)


def _mix(a, b, value):
    return a.lerp(b, _smooth(value))


def _linear_keys(action):
    # Blender 4.3 actions and Blender 4.4+ layered/slotted actions.
    if hasattr(action, "fcurves"):
        curves = action.fcurves
    else:
        curves = [curve for layer in action.layers for strip in layer.strips
                  for bag in strip.channelbags for curve in bag.fcurves]
    for curve in curves:
        for key in curve.keyframe_points:
            key.interpolation = "LINEAR"


def build_response_actions(bpy, rig, target_socket, right_hand_target,
                           route_points, preview_dir):
    """Return {clip: (action, start_frame, end_frame)} at 24 fps.

    Required route keys: entry_root, pickup_root, corridor_root, place_root,
    exit_root, source_grip, source_wrist, destination_grip, destination_wrist,
    lifted_destination_grip. Endpoint transforms must have unit object scale.
    ``target_socket`` remains untouched: calibrate its parent-local transform at
    the returned take-end pose, which this function leaves active. Wrist-to-grip
    offset must be identical at source and destination. Hand orientation remains
    world-constant, so this single calibration holds through the whole carry.
    ``preview_dir`` is reserved for the caller's existing measured review pass.
    """
    del preview_dir
    required = ("entry_root", "pickup_root", "corridor_root", "place_root",
                "exit_root", "source_grip", "source_wrist", "destination_grip",
                "destination_wrist", "lifted_destination_grip")
    points = {key: Vector(route_points[key]) for key in required}
    assert rig.type == "ARMATURE" and rig.name == "BichuraRig"
    assert target_socket.parent == rig and target_socket.parent_type == "BONE"
    assert target_socket.parent_bone == "BichuraHand_R"
    assert right_hand_target.parent is None, "Wrist target must use scene space"
    assert all(abs(value - 1.0) < 1e-6 for value in rig.scale)
    assert not any(bone.constraints for bone in rig.pose.bones), (
        "Build response actions before adding other rig constraints")
    assert (points["source_grip"] - points["source_wrist"]
            - points["destination_grip"] + points["destination_wrist"]).length < 1e-5

    scene = bpy.context.scene
    scene.render.fps = 24
    scene.render.fps_base = 1.0
    rig.rotation_mode = "XYZ"
    yaw = Matrix.Rotation(math.pi, 3, "Z")
    grip_offset = points["source_grip"] - points["source_wrist"]
    helpers, constraints, control_actions = [], [], []

    def helper(name, quaternion=None):
        obj = bpy.data.objects.new(name, None)
        scene.collection.objects.link(obj)
        obj.empty_display_size = .025
        helpers.append(obj)
        if quaternion is not None:
            obj.rotation_mode = "QUATERNION"
            obj.rotation_quaternion = quaternion
        return obj

    def copy_rotation(bone_name, control):
        constraint = rig.pose.bones[bone_name].constraints.new("COPY_ROTATION")
        constraint.name = "W05BakeWorldOrientation"
        constraint.target = control
        constraint.owner_space = "WORLD"
        constraint.target_space = "WORLD"
        constraints.append((rig.pose.bones[bone_name], constraint))

    def ik_chain(end_name, root_name, control, pole):
        constraint = rig.pose.bones[end_name].constraints.new("IK")
        constraint.name = "W05BakeContactIK"
        constraint.target = control
        constraint.pole_target = pole
        constraint.chain_count = 2
        constraint.use_stretch = False
        # Derive roll from the actual rest bones rather than assume XYZ joint axes.
        base = yaw @ rig.data.bones[root_name].head_local
        end = yaw @ rig.data.bones[end_name].tail_local
        root_basis = yaw @ rig.data.bones[root_name].matrix_local.to_3x3()
        pole_axis = (end - base).cross(pole.location - rig.location - base).cross(end - base)
        assert pole_axis.length > 1e-6, f"Degenerate pole for {end_name}"
        pole_axis.normalize()
        constraint.pole_angle = math.atan2(
            root_basis.col[1].dot(root_basis.col[0].cross(pole_axis)),
            root_basis.col[0].dot(pole_axis))
        constraints.append((rig.pose.bones[end_name], constraint))

    rig.location = points["pickup_root"]
    rig.rotation_euler = (0, 0, math.pi)
    bpy.context.view_layer.update()
    orientation = helper("W05BakeHandOrientation", (
        yaw @ rig.data.bones["BichuraHand_R"].matrix_local.to_3x3()).to_quaternion())
    arm_pole = helper("W05BakeElbowPole")
    right_hand_target.location = points["source_wrist"]
    shoulder = rig.matrix_world @ rig.data.bones["BichuraUpperArm_R"].head_local
    arm_pole.location = (shoulder + right_hand_target.location) * .5 + Vector((.6, -.1, .4))
    ik_chain("BichuraForearm_R", "BichuraUpperArm_R", right_hand_target, arm_pole)
    # This direction and zero roll were measured against the actual hand skin,
    # cup wall and support geometry by the export owner.
    constraints[-1][1].pole_angle = 0.0
    copy_rotation("BichuraHand_R", orientation)
    feet = {}
    for side in ("R", "L"):
        foot_name = f"BichuraFoot_{side}"
        rest = rig.data.bones[foot_name]
        ankle = helper(f"W05BakeAnkle_{side}", (
            yaw @ rest.matrix_local.to_3x3()).to_quaternion())
        pole = helper(f"W05BakeKneePole_{side}")
        offset = yaw @ rest.head_local
        pole.location = rig.location + offset + Vector((0, .40, .18))
        ik_chain(f"BichuraShin_{side}", f"BichuraThigh_{side}", ankle, pole)
        copy_rotation(foot_name, ankle)
        feet[side] = (ankle, pole, offset)

    def clear_pose():
        for bone in rig.pose.bones:
            bone.rotation_mode = "XYZ"
            bone.location = (0, 0, 0)
            bone.rotation_euler = (0, 0, 0)
            bone.scale = (1, 1, 1)

    def root_at(clip, t):
        t = min(1.0, max(0.0, t))
        # Lift the arm one short step shy of the apron. Take the last
        # step only after the forearm clears the table edge.
        approach = points["pickup_root"] - Vector((.136, 0, 0))
        if clip == "enter":
            return _mix(points["entry_root"], approach, t)
        if clip == "take":
            return _mix(approach, points["pickup_root"], (t - .38) / .30)
        if clip == "carry":
            if t < .16:
                return points["pickup_root"].copy()
            if t < .55:
                return _mix(points["pickup_root"], points["corridor_root"], (t - .16) / .39)
            if t < .94:
                return _mix(points["corridor_root"], points["place_root"], (t - .55) / .39)
            return points["place_root"].copy()
        if clip == "leave":
            # Start stepping back as the fingers release the rim.
            return _mix(points["place_root"], points["exit_root"], (t - .06) / .94)
        return points["pickup_root" if clip == "take" else
                      "place_root" if clip == "place" else "exit_root"].copy()

    def neutral_wrist(root):
        return root + yaw @ rig.data.bones["BichuraForearm_R"].tail_local

    def wrist_at(clip, t, root):
        if clip == "enter":
            return neutral_wrist(root)
        if clip == "take":
            # Raise outside the tabletop before reaching across its edge.
            raised = neutral_wrist(root)
            raised.z = points["source_wrist"].z + .055
            if t < .30:
                return _mix(neutral_wrist(root), raised, t / .30)
            return _mix(raised, points["source_wrist"], (t - .30) / .55)
        if clip == "carry":
            lift = points["source_wrist"] + Vector((0, 0, .04))
            if t < .16:
                return _mix(points["source_wrist"], lift, t / .16)
            translated = lift + root - points["pickup_root"]
            if t < .55:
                return translated
            destination = points["lifted_destination_grip"] - grip_offset
            route_end = lift + points["place_root"] - points["pickup_root"]
            # Finish the reach during the last traverse, before lowering the cup.
            return translated + (destination - route_end) * _smooth((t - .55) / .39)
        if clip == "place":
            return _mix(points["lifted_destination_grip"] - grip_offset,
                        points["destination_wrist"], min(1.0, t / .84))
        if clip == "leave":
            withdrawn = neutral_wrist(root)
            # The hand skin extends east of the wrist. Retract past the west
            # shelf edge while high, then walk clear before lowering the arm.
            withdrawn.x = root.x + .10
            withdrawn.z = points["destination_wrist"].z + .025
            if t < .06:
                return points["destination_wrist"].copy()
            if t < .20:
                return _mix(points["destination_wrist"], withdrawn, (t - .06) / .14)
            if t < .45:
                return withdrawn
            return _mix(withdrawn, neutral_wrist(root), (t - .45) / .20)
        return neutral_wrist(root)

    def grip_amount(clip, t):
        if clip == "take":
            return .30 * _smooth((t - .72) / .28)
        if clip in ("carry", "place"):
            return .30
        if clip == "leave":
            return .30 * (1.0 - _smooth(t / .06))
        return 0.0

    def gait(clip, t, duration):
        # Target a planted foot within reach until toe-off. The swing foot
        # clears the floor; pelvis settles at both ends instead of snapping.
        walking = clip in ("enter", "take", "carry", "leave")
        envelope = min(_smooth(t / .10), _smooth((1.0 - t) / .10)) if walking else 0.0
        speed = (root_at(clip, t + .005) - root_at(clip, t - .005)).length / .01
        amount = envelope * min(1.0, speed / .12)
        rig.pose.bones["BichuraPelvis"].location.y = -.012 * amount
        # A long sidestep overstretches the short legs on the return.
        cycle = (9.0 if clip in ("carry", "leave") else 12.0) / duration
        duty = .64
        for side, phase in (("R", 0.0), ("L", .5)):
            ankle, pole, offset = feet[side]
            position = t / cycle + phase
            step = math.floor(position)
            local = position - step
            start = (step - phase + duty * .5) * cycle
            contact = root_at(clip, start) + offset
            if local > duty:
                next_contact = root_at(clip, start + cycle) + offset
                swing = (local - duty) / (1.0 - duty)
                contact = _mix(contact, next_contact, swing)
                contact.z += .032 * math.sin(math.pi * swing)
            # Keep each ankle on its side of the hips during the sidestep.
            stance = rig.location + offset
            stride = contact - stance
            stride.x = min(.074, max(-.074, stride.x))
            stride.y = min(.092, max(-.092, stride.y))
            ankle.location = stance + stride * amount
            pole.location = rig.location + offset + Vector((0, .40, .18))
            left_arm = rig.pose.bones["BichuraUpperArm_L"]
            left_arm.rotation_euler.x = .13 * math.sin(t / cycle * math.tau) * amount

    controls = [right_hand_target, arm_pole]
    controls += [control for ankle, pole, _ in feet.values() for control in (ankle, pole)]
    actions = {}
    for clip, duration in _DURATIONS.items():
        assert clip not in bpy.data.actions, f"Action already exists: {clip}"
        rig.animation_data_create()
        action = bpy.data.actions.new(clip)
        action.use_fake_user = True
        rig.animation_data.action = action
        for control in controls:
            control.animation_data_clear()
        for frame in range(1, duration + 2):
            t = (frame - 1) / duration
            scene.frame_set(frame)
            clear_pose()
            root = root_at(clip, t)
            rig.location = root
            rig.rotation_euler = (0, 0, math.pi)
            gait(clip, t, duration)
            right_hand_target.location = wrist_at(clip, t, root)
            bpy.context.view_layer.update()
            shoulder = rig.matrix_world @ rig.pose.bones["BichuraUpperArm_R"].head
            pole_offset = Vector((.6, -.1, .4))
            if clip == "take":
                # Frame-6 skin readback proved the first pole sent the elbow
                # east into the table although the wrist stayed west. Rotate
                # the actual measured pole plane around the shoulder/wrist axis
                # by pi while low, rather than merely negating its world X.
                # Return to its measured contact plane only after lifting high.
                axis = (right_hand_target.location - shoulder).normalized()
                turn = math.pi * (1.0 - _smooth((t - .30) / .30))
                pole_offset = Matrix.Rotation(turn, 3, axis) @ pole_offset
            arm_pole.location = (shoulder + right_hand_target.location) * .5 + pole_offset
            amount = grip_amount(clip, t)
            for digit in ("Thumb", "Index", "Middle", "Ring", "Little"):
                for segment, fraction in ((1, 1.0), (2, .7), (3, .45)):
                    rig.pose.bones[f"Bichura{digit}_{segment:02d}_R"].rotation_euler.x = amount * fraction
            # Keep the gaze on the cup through the lift and put-down.
            gaze = (_smooth(t / .70) if clip == "enter" else
                    1.0 - _smooth((t - .12) / .32) if clip == "leave" else
                    0.0 if clip == "idle" else 1.0)
            rig.pose.bones["BichuraHead"].rotation_euler.y = -.73 * gaze
            rig.pose.bones["BichuraNeck"].rotation_euler.y = -.21 * gaze
            # Body breathing is deliberately quiet; idle closes exactly for looping.
            rig.pose.bones["BichuraChest"].rotation_euler.x = .007 * math.sin(t * math.tau)
            rig.keyframe_insert(data_path="location", frame=frame, group="RootMotion")
            rig.keyframe_insert(data_path="rotation_euler", frame=frame, group="RootMotion")
            for bone in rig.pose.bones:
                bone.keyframe_insert(data_path="location", frame=frame)
                bone.keyframe_insert(data_path="rotation_euler", frame=frame)
            for control in controls:
                control.keyframe_insert(data_path="location", frame=frame)
        for control in controls:
            control_actions.append(control.animation_data.action)
            _linear_keys(control.animation_data.action)
        scene.frame_start, scene.frame_end = 1, duration + 1
        bpy.ops.object.select_all(action="DESELECT")
        rig.select_set(True)
        bpy.context.view_layer.objects.active = rig
        bpy.ops.nla.bake(frame_start=1, frame_end=duration + 1, step=1,
                         only_selected=False, visual_keying=True,
                         clear_constraints=False, use_current_action=True,
                         bake_types={"POSE"})
        _linear_keys(action)
        actions[clip] = (action, 1, duration + 1)

    # All six actions are independent of the authoring controls after this point.
    for bone, constraint in constraints:
        bone.constraints.remove(constraint)
    right_hand_target.animation_data_clear()
    for control in helpers:
        bpy.data.objects.remove(control, do_unlink=True)
    for action in control_actions:
        if action.users == 0:
            bpy.data.actions.remove(action)
    # Retain the baked IK end points but remove the solver's roll around
    # each long bone. Axial twists pinch cloth and ankles under linear skinning.
    chains = [("BichuraThigh_" + side, "BichuraShin_" + side, "BichuraFoot_" + side)
              for side in ("R", "L")]
    chains.append(("BichuraUpperArm_R", "BichuraForearm_R", "BichuraHand_R"))

    def basis_from_rest(bone):
        return bone.matrix.to_3x3() @ bone.bone.matrix_local.to_3x3().transposed()

    for clip, (action, start, end) in actions.items():
        rig.animation_data.action = action
        previous = {}
        for frame in range(start, end + 1):
            scene.frame_set(frame)
            bpy.context.view_layer.update()
            for chain in chains:
                parent = basis_from_rest(rig.pose.bones[chain[0]].parent)
                for name in chain:
                    bone = rig.pose.bones[name]
                    rest = bone.bone.matrix_local.to_3x3()
                    rotation = (basis_from_rest(bone) if name == chain[-1] else
                                rest.col[1].rotation_difference(bone.vector).to_matrix())
                    delta = rest.transposed() @ parent.transposed() @ rotation @ rest
                    angles = (delta.to_euler("XYZ", previous[name]) if name in previous
                              else delta.to_euler("XYZ"))
                    previous[name] = angles.copy()
                    bone.rotation_euler = angles
                    bone.keyframe_insert(data_path="rotation_euler", frame=frame)
                    parent = rotation
        _linear_keys(action)
    action, _, end = actions["take"]
    rig.animation_data.action = action
    scene.frame_set(end)
    bpy.context.view_layer.update()
    return actions
