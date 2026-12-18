#!/usr/bin/env python3
"""
sims-online: make FreeSO's desktop OpenGL effects (Content/OGL/Effects/*.xnb) compile on OpenGL ES.

MonoGame emits GLSL without #extension lines. Pixel shaders that use derivatives (ddx/ddy) or
tex2Dgrad/tex2Dlod need GL_OES_standard_derivatives / GL_EXT_shader_texture_lod on GLES, with the
...EXT function names. This rewrites the GLSL inside each MGFX blob and fixes the length fields.

Usage: patch-gles-shaders.py <effects dir> [--dump <dir>]   (patches in place)
"""
import os
import re
import struct
import sys

LOD_BLOCK_OLD = "#if GL_ARB_shader_texture_lod\r\n"
LOD_BLOCK_NEW = (
    "#if defined(GL_EXT_shader_texture_lod)\r\n"
    "#define texture2DGrad texture2DGradEXT\r\n"
    "#define texture2DProjGrad texture2DProjGradEXT\r\n"
    "#elif defined(GL_ARB_shader_texture_lod)\r\n"
)
PRECISION_OLD = "precision mediump float;"
PRECISION_NEW = ("\r\n#ifdef GL_FRAGMENT_PRECISION_HIGH\r\nprecision highp float;\r\n#else\r\n"
                 "precision mediump float;\r\n#endif\r\n")
DERIV = "#extension GL_OES_standard_derivatives : enable"
# #extension must precede all non-preprocessor tokens in GLSL ES, so enable at the very top
FRAG_DEPTH_EXT = "#ifdef GL_EXT_frag_depth\r\n#extension GL_EXT_frag_depth : enable\r\n#endif\r\n"
LOD_EXT = "#ifdef GL_EXT_shader_texture_lod\r\n#extension GL_EXT_shader_texture_lod : enable\r\n#endif\r\n"


class Reader:
    def __init__(self, data, pos=0):
        self.d, self.p = data, pos

    def take(self, n):
        v = self.d[self.p:self.p + n]
        self.p += n
        return v

    def u8(self):
        return self.take(1)[0]

    def i16(self):
        return struct.unpack('<h', self.take(2))[0]

    def i32(self):
        return struct.unpack('<i', self.take(4))[0]

    def str7(self):  # .NET BinaryReader.ReadString: 7-bit encoded length + UTF-8
        start = self.p
        n = shift = 0
        while True:
            b = self.u8()
            n |= (b & 0x7f) << shift
            shift += 7
            if not b & 0x80:
                break
        self.take(n)
        return self.d[start:self.p]


def patch_glsl(code, is_vertex):
    """
    - '#if GL_ARB_shader_texture_lod' / '#elif GL_EXT_gpu_shader4' test undefined macros: an error in GLSL ES.
      Use defined(), and prefer GL_EXT_shader_texture_lod for texture2DGrad on GLES.
    - desktop effects need highp (depth math); MonoGame declares mediump.
    - derivatives (dFdx/dFdy/fwidth) need GL_OES_standard_derivatives.
    """
    text = code.decode('ascii')
    orig = text
    if 'GL_FRAGMENT_PRECISION_HIGH' in text or LOD_EXT in text:
        return code, False  # already patched
    if LOD_BLOCK_OLD in text:
        text = LOD_EXT + text.replace(LOD_BLOCK_OLD, LOD_BLOCK_NEW)
    text = re.sub(r'^#elif (GL_\w+)\s*$', r'#elif defined(\1)', text, flags=re.M)
    if not is_vertex:
        text = text.replace(PRECISION_OLD, PRECISION_NEW, 1)
        # GLSL ES 1.00 has a single draw buffer: gl_FragData[1+] does not compile. The second (MRT depth)
        # output is only used on desktop (UseMRT is off on Android), so write it to a dummy instead.
        text = re.sub(r'^#define (ps_oC[1-9]) gl_FragData\[[1-9]\]\s*$',
                      lambda m: f"vec4 {m.group(1)}_unused;\r\n#define {m.group(1)} {m.group(1)}_unused\r",
                      text, flags=re.M)
        # gl_FragDepth is not in GLSL ES 1.00: use GL_EXT_frag_depth when the driver has it, else drop the write
        if re.search(r'^#define ps_oDepth gl_FragDepth\s*$', text, flags=re.M):
            text = re.sub(r'^#define ps_oDepth gl_FragDepth\s*$',
                          "#ifdef GL_EXT_frag_depth\r\n#define ps_oDepth gl_FragDepthEXT\r\n#else\r\n"
                          "float ps_oDepth_unused;\r\n#define ps_oDepth ps_oDepth_unused\r\n#endif\r",
                          text, flags=re.M)
            text = FRAG_DEPTH_EXT + text
        if DERIV not in text and re.search(r'\b(dFdx|dFdy|fwidth)\b', text):
            text = DERIV + "\r\n" + text
    return text.encode('ascii'), text != orig


def patch_mgfx(mgfx, name, dump=None):
    r = Reader(mgfx)
    sig, version = r.take(4), None
    assert sig == b'MGFX', name
    version = r.u8()
    r.u8()  # profile
    r.i32()  # effect key
    out = bytearray(mgfx[:r.p])

    start = r.p
    for _ in range(r.i32()):  # constant buffers
        r.str7()
        r.i16()
        for _ in range(r.i32()):
            r.i32()
            r.take(2)
    out += mgfx[start:r.p]

    count = r.i32()
    out += struct.pack('<i', count)
    changed = 0
    for s in range(count):
        start = r.p
        is_vertex = r.u8() != 0
        entry = b''
        if version > 10:
            r.str7()
            entry = r.str7()
        out += mgfx[start:r.p]
        code = r.take(r.i32())
        new, did = patch_glsl(code, is_vertex)
        changed += did
        if dump:
            ep = entry[1:].decode(errors='replace') if entry else str(s)
            with open(os.path.join(dump, f"{name}.{s}.{ep}.{'vs' if is_vertex else 'ps'}.glsl"), 'wb') as f:
                f.write(new)
        out += struct.pack('<i', len(new)) + new
        start = r.p
        for _ in range(r.u8()):  # samplers
            r.take(3)  # type, texture slot, sampler slot
            if r.u8():  # sampler state
                r.take(3 + 4 + 1 + 4 + 4 + 4)  # address UVW, border color, filter, max aniso, max mip, lod bias
            r.str7()
            r.u8()
        r.take(r.u8())  # constant buffer indices
        for _ in range(r.u8()):  # attributes
            r.str7()
            r.take(2 + 2)  # usage, index, location
        out += mgfx[start:r.p]
    out += mgfx[r.p:]  # parameters, techniques... unchanged
    return bytes(out), changed


def patch_xnb(path, dump=None):
    data = open(path, 'rb').read()
    assert data[:3] == b'XNB' and data[5] & 0xC0 == 0, f"{path}: compressed XNB not supported"
    i = data.find(b'MGFX')
    blob_len = struct.unpack('<i', data[i - 4:i])[0]
    assert blob_len == len(data) - i, f"{path}: unexpected layout"
    new_blob, changed = patch_mgfx(data[i:], os.path.basename(path), dump)
    if not changed and not dump:
        return 0
    out = bytearray(data[:i - 4]) + struct.pack('<i', len(new_blob)) + new_blob
    out[6:10] = struct.pack('<i', len(out))
    if changed:
        open(path, 'wb').write(out)
    return changed


def main():
    folder = sys.argv[1]
    dump = sys.argv[3] if len(sys.argv) > 3 and sys.argv[2] == '--dump' else None
    if dump:
        os.makedirs(dump, exist_ok=True)
    for f in sorted(os.listdir(folder)):
        if f.endswith('.xnb'):
            n = patch_xnb(os.path.join(folder, f), dump)
            if n:
                print(f"patched {n} pixel shader(s) in {f}")


if __name__ == '__main__':
    main()
