from PIL import Image,ImageDraw,ImageFilter
from pathlib import Path
import math
S=1024
D=Image.new("RGBA",(S,S),(0,0,0,0))
mask=Image.new("L",(S,S),0); md=ImageDraw.Draw(mask)
md.rounded_rectangle((42,42,982,982),radius=214,fill=255)
bg=Image.new("RGBA",(S,S))
px=bg.load()
for y in range(S):
    for x in range(S):
        a=max(0,1-math.hypot((x-790)/920,(y-180)/920))
        b=max(0,1-math.hypot((x-210)/700,(y-850)/700))
        px[x,y]=(int(13+17*a+7*b),int(16+27*a+26*b),int(23+46*a+35*b),255)
D.paste(bg,(0,0),mask)
dr=ImageDraw.Draw(D)
dr.rounded_rectangle((57,57,967,967),radius=205,outline=(54,66,84,255),width=6)
# floating capsule silhouette, original monogram
dr.rounded_rectangle((148,329,876,695),radius=183,fill=(3,5,8,255),outline=(66,87,98,255),width=5)
halo=Image.new("RGBA",(S,S),(0,0,0,0)); hd=ImageDraw.Draw(halo)
hd.ellipse((708,399,803,494),fill=(63,224,184,120));halo=halo.filter(ImageFilter.GaussianBlur(35));D=Image.alpha_composite(D,halo);dr=ImageDraw.Draw(D)
# W is drawn as a pair of angled paths (not a typeface).
pts=[(270,428),(340,584),(421,460),(493,584),(560,428)]
dr.line(pts,fill=(241,247,249,255),width=55,joint="curve")
for x,y in pts:dr.ellipse((x-27,y-27,x+27,y+27),fill=(241,247,249,255))
dr.ellipse((732,423,777,468),fill=(94,240,199,255))
dr.rounded_rectangle((628,526,785,554),radius=14,fill=(120,132,149,255))
dr.rounded_rectangle((628,573,741,595),radius=11,fill=(49,64,79,255))
out=Path(__file__).resolve().parent
large=D.resize((256,256),Image.Resampling.LANCZOS)
large.save(out/'wech-island.png')
large.save(out/'wech-island.ico',sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
print('WECH icon created:',out/'wech-island.ico')
