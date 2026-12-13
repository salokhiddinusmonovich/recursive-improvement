# Small node-graph helpers for the bakes (Blender 4/5 ShaderNodeMix API)
import bpy


def mix(nt, fac, a, b, blend='MIX'):
    n = nt.nodes.new("ShaderNodeMix")
    n.data_type = 'RGBA'
    n.blend_type = blend
    _in(nt, n.inputs["Factor_Float"] if "Factor_Float" in n.inputs else n.inputs[0], fac)
    _in(nt, _sock(n, "A_Color", 6), a)
    _in(nt, _sock(n, "B_Color", 7), b)
    return _out(n, "Result_Color", 2)


def _sock(n, ident, idx):
    for s in n.inputs:
        if s.identifier == ident:
            return s
    return n.inputs[idx]


def _out(n, ident, idx):
    for s in n.outputs:
        if s.identifier == ident:
            return s
    return n.outputs[idx]


def _in(nt, sock, v):
    if isinstance(v, (int, float)):
        sock.default_value = v
    elif isinstance(v, tuple):
        sock.default_value = (*v, 1) if len(v) == 3 else v
    else:
        nt.links.new(v, sock)


def math_(nt, op, a, b=0.0, clamp=True):
    n = nt.nodes.new("ShaderNodeMath")
    n.operation = op
    n.use_clamp = clamp
    _in(nt, n.inputs[0], a)
    _in(nt, n.inputs[1], b)
    return n.outputs[0]


def ramp(nt, x, lo, hi):
    """smoothstep-like remap of x from [lo, hi] to [0, 1]"""
    n = nt.nodes.new("ShaderNodeMapRange")
    n.interpolation_type = 'SMOOTHSTEP'
    _in(nt, n.inputs["From Min"], lo)
    _in(nt, n.inputs["From Max"], hi)
    _in(nt, n.inputs["Value"], x)
    return n.outputs["Result"]


def position(nt):
    return nt.nodes.new("ShaderNodeNewGeometry").outputs["Position"]


def sep_z(nt, vec):
    n = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(vec, n.inputs[0])
    return n.outputs


def noise(nt, vec, scale, detail=6.0, rough=0.6, stretch=None):
    if stretch is not None:
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = stretch
        nt.links.new(vec, mp.inputs["Vector"])
        vec = mp.outputs["Vector"]
    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = scale
    n.inputs["Detail"].default_value = detail
    n.inputs["Roughness"].default_value = rough
    nt.links.new(vec, n.inputs["Vector"])
    return n.outputs["Fac"]


def ao(nt, dist=0.2, samples=16):
    n = nt.nodes.new("ShaderNodeAmbientOcclusion")
    n.samples = samples
    n.inputs["Distance"].default_value = dist
    return n.outputs["AO"]
