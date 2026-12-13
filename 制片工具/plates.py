"""在 Blender 后台从同一组环拍相机反算六张固定屏底片，长度单位 mm。"""
from math import atan2,ceil,cos,degrees,floor,radians,sin,sqrt
from pathlib import Path
import json
import sys

import bpy
import numpy as np
import OpenImageIO as oi
from mathutils import Vector

job=json.loads(Path(sys.argv[sys.argv.index("--")+1]).read_text(encoding="utf-8-sig"))
out=Path(job["output"])
nx,ny,levels=job["width"],job["height"],job["levels"]
ppi,lpi=job["ppi"],job["lpi"]
step,d=25.4/ppi,25.4/lpi
W,H=nx*step,ny*step
R,a=500,W*sqrt(3)/2
n=max(1,floor(ppi/lpi+.5))
m=2*ceil(W/(2*d))
edges=np.clip(d*(np.arange(m+1)-m/2),-W/2,W/2)
u=(edges[1:]+edges[:-1])/2
scene=bpy.context.scene


def progress(percent,message):
    print(f"PLATE {percent} {message}",flush=True)


def directions():
    if n==1:
        return [0.]
    if n==2:
        return [-30.,30.]
    left=(n-1)//2
    v=np.r_[np.linspace(-30,0,left+1)[:-1],np.linspace(0,30,n-left)]
    # 与六帧方案相同，保留正面及两条公共棱，优先落到 2° 网格。
    if n<=31:
        v=2*np.rint(v/2)
    return list(map(float,v))


def eye(b):
    t=radians(b)
    return R*sin(t),R*cos(t)-a


def camera():
    meshes=[o for o in bpy.context.view_layer.objects if o.type=="MESH" and not o.hide_render]
    if not meshes:
        raise ValueError("当前视图层没有参与渲染的网格")
    points=[o.matrix_world@Vector(v) for o in meshes for v in o.bound_box]
    low=Vector(tuple(map(min,zip(*points))))
    high=Vector(tuple(map(max,zip(*points))))
    center=(low+high)/2
    half=(high-low)/2
    extent=max(half.xy.length,half.z)
    if extent<=0:
        raise ValueError("模型尺寸为零")
    scale=min(.875*H/max(2*half.z,1e-9),.97*a/max(half.xy.length,1e-9))
    # 取景宽度覆盖模型外接圆的透视投影，屏面投影时恢复毫米尺度。
    span=max(W,2.05*half.xy.length*scale*R/sqrt(R**2-(half.xy.length*scale)**2))
    spanY=max(H,2.05*half.z*scale*R/(R-half.xy.length*scale))
    cam=bpy.data.objects.new("EInkOrbit",bpy.data.cameras.new("EInkOrbit"))
    scene.collection.objects.link(cam)
    scene.camera=cam
    cam.data.sensor_fit="HORIZONTAL"
    cam.data.lens=cam.data.sensor_width*R/span
    cam.data.clip_start=(R/scale-extent)*.01 if extent<R/scale else R/scale*.0001
    cam.data.clip_end=R/scale+3*extent
    if not any(o.type=="LIGHT" and not o.hide_render for o in scene.objects):
        sun=bpy.data.objects.new("EInkSun",bpy.data.lights.new("EInkSun","SUN"))
        scene.collection.objects.link(sun)
        sun.rotation_euler=(radians(38),0,radians(-20))
        sun.data.energy=2
    r=scene.render
    r.engine="BLENDER_EEVEE"
    if hasattr(scene,"eevee"):
        scene.eevee.taa_render_samples=8
    r.use_border=r.use_compositing=r.use_sequencer=r.use_multiview=False
    r.film_transparent=True
    r.image_settings.file_format="PNG"
    r.image_settings.color_mode="RGBA"
    r.image_settings.color_depth="8"
    r.pixel_aspect_x=r.pixel_aspect_y=1
    r.resolution_percentage=100
    density=min(1/step,2400/max(span,spanY))
    r.resolution_x=max(16,ceil(span*density))
    r.resolution_y=max(16,ceil(spanY*density))
    return cam,center,R/scale,r.resolution_x/span,2*half.z*scale


def capture(shots):
    cam,center,dist,pixels,modelHeight=camera()
    for j,angle in enumerate(shots):
        progress(3+int(60*j/len(shots)),f"Blender  {j+1}/{len(shots)}  {angle:g} deg")
        t=radians(angle)
        cam.location=center+Vector((sin(t),-cos(t),0))*dist
        cam.rotation_euler=(center-cam.location).to_track_quat("-Z","Y").to_euler()
        bpy.context.view_layer.update()
        scene.render.filepath=str(shots[angle])
        bpy.ops.render.render(write_still=True)
    return pixels,modelHeight


def project(path,b,pixels):
    # 按屏面窗口反投影。位于同一观察点的相邻面共享同一张 RGBA 图。
    config=oi.ImageSpec()
    config.attribute("oiio:UnassociatedAlpha",1)
    inp=oi.ImageInput.open(str(path),config)
    rgba=inp.read_image(format=oi.UINT8).astype(np.float32)
    inp.close()
    gray=rgba[:,:,:3]@np.array([.299,.587,.114],np.float32)
    ink=(255-np.clip((gray-36)*1.2,0,255))*(rgba[:,:,3]/255)
    h,w=ink.shape
    s,c=sin(radians(b)),cos(radians(b))
    vertical=(np.arange(ny)+.5-ny/2)*step
    pane=np.zeros((m,ny),np.float32)
    for f in (.125,.375,.625,.875):
        x=edges[:-1]+f*np.diff(edges)
        k=pixels*R/(R-a*c-x*s)
        xx=w/2-.5+k*(x*c-a*s)
        yy=h/2-.5+k[:,None]*vertical
        ix=np.floor(xx).astype(int).clip(0,w-2)
        iy=np.floor(yy).astype(int).clip(0,h-2)
        fx=(xx-ix)[:,None]
        fy=yy-iy
        inside=(xx[:,None]>=0)&(xx[:,None]<w-1)&(yy>=0)&(yy<h-1)
        for dx,wx in ((0,1-fx),(1,fx)):
            pane+=.25*inside*wx*((1-fy)*ink[iy,ix[:,None]+dx]+fy*ink[iy+1,ix[:,None]+dx])
    return pane


def transfer(b):
    # 柱镜边缘按真实开口裁切。折射点允许落到邻镜圆弧。
    X,Z=eye(b)
    nr=512
    r=.60*d
    h=sqrt(r*r-d*d/4)
    sag=r-h
    pos=edges[:-1,None]+np.diff(edges)[:,None]*(np.arange(nr)+.5)/nr
    slope=(X-pos)/Z
    good=np.ones_like(pos,dtype=bool)
    if job["radial"]:
        start=pos+sag*slope
        end=start+.30*slope
        center=(np.floor(start/.20)+.5)*.20
        k=1+.30/(a+sag)
        good=(np.abs(start-center)<.095)&(np.abs(end-center*k)<(.20*k-.01)/2)
    if not good.any():
        return None
    c=1/np.hypot(1,slope)
    s=slope*c
    t=np.zeros_like(pos)
    hit=np.zeros_like(pos)
    for j in range(m):
        axis=(np.arange(m)[:,None]+.5-m/2+np.sign(s)*j)*d
        v=(pos-axis)*c-h*s
        ok=good&(np.abs(v)<=r)&(np.abs(axis)<m*d/2)
        if not ok.any():
            break
        dist=(axis-pos)*s-h*c+np.sqrt(np.maximum(0,r*r-v*v))
        closer=ok&(dist>t)
        hit[closer]=axis[closer]
        t[closer]=dist[closer]
    x,y=pos+t*s,t*c
    nxr,nyr=(x-hit)/r,(y+h)/r
    dot=nxr*s+nyr*c
    q=dot/1.5-np.sqrt(1-(1-dot*dot)/2.25)
    col=np.floor((x-(y+1.8*d-sag)*(q*nxr-s/1.5)/(q*nyr-c/1.5))/step+nx/2).astype(int)
    good&=(t>0)&(col>=0)&(col<nx)
    codes=(np.arange(m)[:,None]*nx+col)[good]
    idx,hits=np.unique(codes,return_counts=True)
    return idx//nx,idx%nx,hits.astype(np.float32)/nr


def sparse(i,j,val,rows):
    # 同一行内按序号分组，每组行号互异，便于向量化累加。
    order=np.argsort(i,kind="stable")
    count=np.bincount(i,minlength=rows)
    start=count.cumsum()-count
    for k in range(count.max()):
        active=np.flatnonzero(count>k)
        idx=order[start[active]+k]
        yield active,j[idx],val[idx]


def operator(views):
    # 根据真实光路建立稀疏正规方程。相邻面的采样点参与最近机位判定。
    choices=np.unique([v+off for off in (-60,0,60) for v in views])
    terms=[[] for _ in views]
    gram=[]
    stepAngle=min(2,60/max(1,n-1))
    for b in np.arange(-ceil(90/stepAngle),ceil(90/stepAngle)+1)*stepAngle:
        if eye(b)[1]<=0:
            continue
        ray=transfer(b)
        if ray is None:
            continue
        i,j,val=ray
        t=radians(b)
        w=R**2*eye(b)[1]/(R-a*cos(t)-u*sin(t))**3*np.diff(edges)/d
        weighted=(w[i]*val).astype(np.float32)
        dist=np.abs(choices-b)
        near=choices[dist<=dist.min()+1e-7]
        for k,v in enumerate(views):
            if v in near:
                terms[k].append((j*m+i,weighted/len(near)))
        # 外积按柱镜独立累加。只保存实际被同一束光命中的列对。
        for shift in range(np.bincount(i,minlength=m).max()):
            ii=np.flatnonzero(i[:len(i)-shift]==i[shift:])
            gram.append((j[ii]*nx+j[ii+shift],weighted[ii]*val[ii+shift]))
    def merge(terms,size):
        if not terms:
            raise ValueError("没有可用光路，请核对光栅参数与屏幕尺寸")
        key,vals=zip(*terms)
        ids,inv=np.unique(np.concatenate(key),return_inverse=True)
        return ids//size,ids%size,np.bincount(inv,weights=np.concatenate(vals)).astype(np.float32)
    i,j,v=merge(gram,nx)
    off=i!=j
    i,j,v=np.r_[i,j[off]],np.r_[j,i[off]],np.r_[v,v[off]]
    rate=np.float32(1/np.bincount(i,weights=v).max())
    return list(sparse(i,j,v,nx)),rate,[list(sparse(*merge(t,m),nx)) for t in terms]


def solve(rhs,gram,rate):
    x=np.zeros_like(rhs)
    v=x
    for k in range(20):
        grad=rhs.copy()
        for i,j,weights in gram:
            grad[i]-=weights[:,None]*v[j]
        new=np.clip(v+rate*grad,0,255)
        v=new+k/(k+3)*(new-x)
        x=new
    return np.rint(np.rint((255-x)*((levels-1)/255))*(255/(levels-1))).astype(np.uint8).T.copy()


def main():
    views=directions()
    angles=[[round((i*60+v)%360,7) for v in views] for i in range(6)]
    shots={b:Path(__file__).parent/f"view{b:.7f}.png" for row in angles for b in row}
    pixels,modelHeight=capture(shots)
    progress(64,"Optics")
    gram,rate,maps=operator(views)
    lines=["# 六面墨水屏底片","",f"模型 {Path(bpy.data.filepath).name}，取景高度 {modelHeight:.2f} mm，观察半径 {R} mm。",
           f"屏幕 {nx}×{ny} px，{levels} 级灰度，{ppi:g} PPI，{W:.3f}×{H:.3f} mm。",
           f"柱镜 {lpi:g} LPI，节距 {d:.6f} mm，每周期 {ppi/lpi:.6f} 列，每面 {n} 帧，共用 {len(shots)} 个环拍机位。",
           "径向隔片，节距 0.20 mm，外伸 0.30 mm，壁厚 0.01 mm。" if job["radial"] else "普通柱镜，无隔片。",
           "柱镜折射率 1.50，曲率半径 0.60 倍节距，镜顶至墨水层 1.80 倍节距。中心对准柱镜分界。",
           "各面从外侧正视安装，H1 朝向世界 −Y，向 +X 方向依次为 H2 至 H6。按原像素上屏。",
           "","| 相对环拍角 β | 屏心角 α | H1 | H2 | H3 | H4 | H5 | H6 |","|---:|---:|---:|---:|---:|---:|---:|---:|"]
    for k,b in enumerate(views):
        lines.append(f"| {b:g}° | {degrees(atan2(*eye(b))):.4f}° |"+"".join(f" {row[k]:g}° |" for row in angles))
    for face,row in enumerate(angles):
        progress(69+face*5,f"H{face+1}")
        rhs=np.zeros((nx,ny),np.float32)
        for b,v,op in zip(row,views,maps):
            pane=project(shots[b],v,pixels)
            for i,j,w in op:
                rhs[i]+=w[:,None]*pane[j]
        image=solve(rhs,gram,rate)
        file=str(out/f"H{face+1}.png")
        writer=oi.ImageOutput.create(file)
        if not writer.open(file,oi.ImageSpec(nx,ny,1,oi.UINT8)) or not writer.write_image(image[:,:,None]) or not writer.close():
            raise IOError(file)
        verify=oi.ImageInput.open(file)
        saved=verify.read_image(format=oi.UINT8)
        verify.close()
        if not np.array_equal(saved,image[:,:,None]):
            raise IOError("底片像素校验失败 "+file)
    (out/"参数.md").write_text("\n".join(lines[:2])+"\n"+"\n\n".join(lines[2:8])+"\n"+"\n".join(lines[8:])+"\n",encoding="utf8")
    progress(100,"OK")


main()
