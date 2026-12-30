"""Read-only geometry/alpha diagnostics for private music UI screenshots."""
from pathlib import Path
from PIL import Image
import sys
root=Path(sys.argv[1]); scale=float(sys.argv[2]) if len(sys.argv)>2 else 1.0
expected={'idle-private.png':(80,24),'playing-private.png':(150,32),'expanded-private.png':(290,128)}
fail=[]
for name,dims in expected.items():
    p=root/name
    if not p.exists():fail.append(name+' missing');continue
    with Image.open(p) as im:
        alpha=im.convert('RGBA').getchannel('A');hist=alpha.histogram();area=im.width*im.height;box=alpha.getbbox()
        dimensions=abs(im.width-dims[0]*scale)<=2 and abs(im.height-dims[1]*scale)<=2
        transparent=hist[0]/area;partial=sum(hist[1:255])/area
        valid=dimensions and box is not None
        print(f'{name}: {im.width}x{im.height} expected {dims} DIP at {scale:.2f}x, alpha bbox={box}, transparent {transparent:.1%}, partial {partial:.1%}, {"PASS" if valid else "FAIL"}')
        if not valid:fail.append(name)
print('Review the screenshots by eye for clipped/overlapping controls and contrast; alpha does not establish readability or native backdrop blur.')
if fail:raise SystemExit('Failed: '+', '.join(fail))
