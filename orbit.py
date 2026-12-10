"""由 capture.py 在 Blender 后台进程中运行。"""
import sys
from math import hypot, radians, tan
from pathlib import Path

import bpy
from mathutils import Matrix, Vector


def frame_model(scene):
    meshes=[obj for obj in scene.objects if obj.type=="MESH" and not obj.hide_render]
    if not meshes:
        raise RuntimeError("场景没有可用于自动取景的网格。")
    points=[obj.matrix_world@Vector(v) for obj in meshes for v in obj.bound_box]
    low=Vector([min(axis) for axis in zip(*points)])
    high=Vector([max(axis) for axis in zip(*points)])
    center=(low+high)/2
    half=(high-low)/2
    radius=hypot(half.x,half.y)
    data=bpy.data.cameras.new("AutoCamera")
    camera=bpy.data.objects.new("AutoCamera",data)
    scene.collection.objects.link(camera)
    aspect=scene.render.resolution_x*scene.render.pixel_aspect_x/(scene.render.resolution_y*scene.render.pixel_aspect_y)
    data.sensor_fit="HORIZONTAL"
    distance=radius+1.08*max(radius,half.z*aspect)/tan(data.angle_x/2)
    camera.location=center+Vector((0,-distance,0))
    camera.rotation_euler.x=radians(90)
    data.clip_end=max(data.clip_end,distance+2*radius)
    scene.camera=camera
    if not any(obj.type=="LIGHT" and not obj.hide_render for obj in scene.objects):
        sun=bpy.data.lights.new("AutoSun","SUN")
        sun.energy=1.1
        sun.angle=radians(15)
        light=bpy.data.objects.new("AutoSun",sun)
        scene.collection.objects.link(light)
        light.rotation_euler=(radians(45),0,radians(30))
        scene.world=bpy.data.worlds.new("AutoWorld")
        scene.world.use_nodes=True
        background=next(n for n in scene.world.node_tree.nodes if n.type=="BACKGROUND")
        background.inputs[0].default_value=(1,1,1,1)
        background.inputs[1].default_value=0.24
    return camera,center


def render():
    folder=Path(sys.argv[sys.argv.index("--")+1])
    scene=bpy.context.scene
    camera=scene.camera
    if camera is None:
        camera,center=frame_model(scene)
    else:
        parent=camera.parent
        center=parent.matrix_world.translation.copy() if parent and parent.type=="EMPTY" else Vector((0,0,0))
    bpy.context.view_layer.update()
    start=camera.matrix_world.copy()
    if (start.translation-center).xy.length<1e-6:
        raise RuntimeError("摄像机位于旋转轴上，请将摄像机水平移离旋转中心。")
    print(f"活动摄像机 {camera.name}，旋转中心 {center}，场景帧 {scene.frame_current}",flush=True)

    # 独立相机保留镜头参数，不旋转父物体及其余子对象。
    orbit=bpy.data.objects.new("OrbitCamera",camera.data)
    scene.collection.objects.link(orbit)
    scene.camera=orbit
    settings=scene.render
    settings.use_multiview=False
    settings.film_transparent=True
    settings.image_settings.file_format="PNG"
    settings.image_settings.color_mode="RGBA"
    settings.image_settings.color_depth="8"
    for angle in range(0,360,18):
        rotation=Matrix.Rotation(radians(angle),4,"Z")
        orbit.matrix_world=Matrix.Translation(center)@rotation@Matrix.Translation(-center)@start
        bpy.context.view_layer.update()
        settings.filepath=str(folder/f"{angle:03d}.png")
        print(f"[{angle//18+1:02d}/20] {angle:03d}°",flush=True)
        bpy.ops.render.render(write_still=True)


render()
