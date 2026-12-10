"""运行 python capture.py [模型.blend]，或将文件拖到开始环拍.bat。"""
import shutil
import subprocess
import sys
from pathlib import Path

from PIL import Image


def choose():
    from tkinter import Tk, filedialog

    root=Tk()
    root.withdraw()
    name=filedialog.askopenfilename(title="选择环拍场景",filetypes=[("Blender 场景","*.blend")])
    root.destroy()
    return name


def convert(source,folders):
    with Image.open(source) as image:
        rgba=image.convert("RGBA")
        white=Image.new("RGB",image.size,"white")
        white.paste(rgba,mask=rgba.getchannel("A"))
    white.save(source)
    gray=white.convert("L")
    for levels,folder in zip((16,4,2),folders):
        step=255//(levels-1)
        table=[((v+step//2)//step)*step for v in range(256)]
        result=gray.point(table)
        if levels==2:
            result=result.convert("1",dither=Image.Dither.NONE)
        result.save(folder/source.name)


def main():
    if len(sys.argv)>2:
        sys.exit("每次请选择一个 .blend 文件。")
    name=sys.argv[1] if len(sys.argv)==2 else choose()
    if not name:
        return
    scene=Path(name).resolve()
    if not scene.is_file() or scene.suffix.lower()!=".blend":
        sys.exit("请选择已保存的 .blend 文件。")
    blender=Path(r"D:\Blender 5.0\blender.exe")
    if not blender.is_file():
        blender=shutil.which("blender")
    if not blender:
        sys.exit("找不到 Blender，请在 capture.py 中填写 blender.exe 的路径。")

    base=scene.with_name(scene.stem+"_环拍")
    output=base
    index=2
    while output.exists():
        output=base.with_name(f"{base.name}_{index}")
        index+=1
    output.mkdir()
    folders=[output/n for n in ("01_原图","02_16灰度","03_4灰度","04_黑白二值")]
    for folder in folders:
        folder.mkdir()
    print(f"输出目录：{output}",flush=True)
    renderer=Path(__file__).with_name("orbit.py").resolve()
    run=subprocess.run([str(blender),"-b","--factory-startup","--disable-autoexec",
                        str(scene),"--python-exit-code","1","--python",str(renderer),
                        "--",str(folders[0])])
    if run.returncode:
        sys.exit(f"渲染中断，已生成的原图保存在 {folders[0]}。请查看上方 Blender 报错。")
    for angle in range(0,360,18):
        convert(folders[0]/f"{angle:03d}.png",folders[1:])
    print(f"完成，4 组各 20 张 PNG，共 80 张。\n{output}")


if __name__=="__main__":
    main()
