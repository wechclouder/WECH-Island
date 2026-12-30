import ctypes as c, pathlib, sys
p=pathlib.Path(sys.argv[1]); source=p.read_bytes()
dll=c.WinDLL("d3dcompiler_47.dll")
fn=dll.D3DCompile
fn.argtypes=[c.c_void_p,c.c_size_t,c.c_char_p,c.c_void_p,c.c_void_p,c.c_char_p,c.c_char_p,c.c_uint,c.c_uint,c.POINTER(c.c_void_p),c.POINTER(c.c_void_p)]
fn.restype=c.c_long
blob=c.c_void_p(); errors=c.c_void_p()
r=fn(source,len(source),b"Lens.hlsl",None,None,b"main",b"ps_2_0",0,0,c.byref(blob),c.byref(errors))
def blob_bytes(b):
 v=c.cast(b,c.POINTER(c.POINTER(c.c_void_p))).contents
 ptr=c.WINFUNCTYPE(c.c_void_p,c.c_void_p)(v[3])(b)
 size=c.WINFUNCTYPE(c.c_size_t,c.c_void_p)(v[4])(b)
 return c.string_at(ptr,size)
if r<0: raise RuntimeError(blob_bytes(errors).decode(errors="replace") if errors else hex(r & 0xffffffff))
raw=blob_bytes(blob); assert raw[:4]==b"\x00\x02\xff\xff",raw[:4]
p.with_suffix(".ps").write_bytes(raw);print("PS_2_0 compiled",len(raw),"bytes")
