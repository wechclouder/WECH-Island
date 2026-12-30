"""Composite real WPF QA renders on a generated neutral canvas, silent MP4."""
import math,sys,pathlib,subprocess
from PIL import Image,ImageDraw,ImageFont
import imageio_ffmpeg
source=pathlib.Path(sys.argv[1]); output=pathlib.Path(sys.argv[2]); frames=sorted(source.glob('frame-*.png'))
assert len(frames)==96, f'Expected 96 frames, got {len(frames)}'
W,H=800,500
bg=Image.new('RGBA',(W,H));px=bg.load()
for y in range(H):
 for x in range(W):
  q=max(0,1-math.hypot((x-160)/700,(y-120)/550));r=max(0,1-math.hypot((x-640)/550,(y-400)/450))
  px[x,y]=(int(16+q*24+r*32),int(20+q*28+r*13),int(29+q*42+r*34),255)
d=ImageDraw.Draw(bg)
try:
 title=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',22);sub=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',13)
except: title=sub=ImageFont.load_default()
d.text((28,22),'WECH ISLAND / MUSIC',fill=(241,242,248,255),font=title)
d.text((28,H-32),'Actual Windows UI · Synthetic visual demonstration · Silent',fill=(187,196,213,255),font=sub)
cmd=[imageio_ffmpeg.get_ffmpeg_exe(),'-y','-f','rawvideo','-pixel_format','rgb24','-video_size',f'{W}x{H}','-framerate','16','-i','-','-an','-c:v','libx264','-preset','fast','-crf','19','-pix_fmt','yuv420p','-movflags','+faststart',str(output)]
proc=subprocess.Popen(cmd,stdin=subprocess.PIPE,stderr=subprocess.DEVNULL)
for p in frames:
 with Image.open(p) as sourceim:
  im=sourceim.convert('RGBA'); im=im.resize((im.width*2,im.height*2),Image.Resampling.LANCZOS)
  canvas=bg.copy();canvas.alpha_composite(im,((W-im.width)//2,(H-im.height)//2));proc.stdin.write(canvas.convert('RGB').tobytes())
proc.stdin.close();assert proc.wait()==0 and output.stat().st_size>10000
print(f'VIDEO {output.name}: {len(frames)} frames at 16fps, 6s, {W}x{H}, silent, bytes={output.stat().st_size}')
