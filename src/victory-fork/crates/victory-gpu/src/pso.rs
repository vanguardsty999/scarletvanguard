//! Device methods #57 and #67: `Deserialize{Graphics,Compute}PipelineStateX`.
//!
//! The GDK's `D3D12XBOX_DESERIALIZE_GRAPHICS_PIPELINE_STATE` is a root
//! signature, the packet and metadata pairs, then seven shader pairs (PS, VS,
//! GS, ES, HS, LS, FS); compute has one (CS). The packet and metadata are the
//! driver's own and are copied by D3D12.X, so we only check that each pair is
//! consistent. GPU instructions are raw RDNA2 code the GPU executes in place:
//! there is no container conversion in the GDK, so a shader is taken only
//! when its bytes (or its metadata) are a DXBC container we already translate,
//! or a known `FSPX` program. Everything else is refused, with out left null.
//!
//! The FFX upscaler's slot-0x218 path has a different description and stays in
//! [`pipeline::deserialize_compute_x`].

#![allow(clippy::not_unsafe_ptr_arg_deref)]

use std::mem::{offset_of, size_of};
use std::sync::atomic::{AtomicU32, Ordering};

use crate::object::{E_INVALIDARG, E_NOTIMPL, E_POINTER, HRESULT, Iid, This};
use crate::pipeline::{self, Bytecode, ComputeHead, GraphicsHead};

/// Largest shader or pair accepted from a serialized state.
const LIMIT: usize = 16 << 20;

#[repr(C)]
#[derive(Clone, Copy, Default)]
struct ShaderState {
    code: usize,
    size: usize,
    meta: usize,
    meta_size: usize,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct Header {
    root: usize,
    packet: usize,
    packet_size: usize,
    meta: usize,
    meta_size: usize,
}

#[repr(C)]
struct GraphicsState {
    header: Header,
    stages: [ShaderState; 7],
}
const _: () = assert!(offset_of!(GraphicsState, stages) == 0x28);
const _: () = assert!(size_of::<GraphicsState>() == 0x108);

#[repr(C)]
struct ComputeState {
    header: Header,
    stages: [ShaderState; 1],
}
const _: () = assert!(size_of::<ComputeState>() == 0x48);

/// GDK's stage order. Export, load and fetch shaders have no counterpart in
/// our graphics state; the struct has no domain shader.
const GRAPHICS_STAGES: [&str; 7] = [
    "pixel", "vertex", "geometry", "export", "hull", "load", "fetch",
];

fn reject(why: &'static str) {
    static N: AtomicU32 = AtomicU32::new(0);
    let n = N.fetch_add(1, Ordering::Relaxed) + 1;
    if n <= 8 || n.is_power_of_two() {
        tracing::warn!(
            why,
            calls = n,
            "a serialized pipeline state was refused; the title goes without it"
        );
    }
}

/// Reads title memory, failing closed on an unreadable page. Unit tests pass
/// owned descriptions, which the same read reaches.
fn bytes(at: usize, size: usize) -> Option<Vec<u8>> {
    if at == 0 || size == 0 || size > LIMIT {
        return None;
    }
    let mut out = vec![0u8; size];
    #[cfg(windows)]
    let ok = crate::host::read_into(at as *const u8, &mut out);
    #[cfg(not(windows))]
    let ok = {
        // SAFETY: a description the test owns.
        unsafe { std::ptr::copy_nonoverlapping(at as *const u8, out.as_mut_ptr(), size) };
        true
    };
    ok.then_some(out)
}

/// A pair of pointer and size is either absent or a bounded, present blob.
fn pair(at: usize, size: usize) -> bool {
    (at == 0 && size == 0) || (at != 0 && size != 0 && size <= LIMIT)
}

/// Reads the header and shader pairs without dereferencing title pointers.
fn state(at: *const u8, stages: usize) -> Option<(Header, Vec<ShaderState>)> {
    if at.is_null() || stages == 0 {
        return None;
    }
    let count = 5 + 4 * stages;
    let mut raw = vec![0u8; count * 8];
    #[cfg(windows)]
    let ok = crate::host::read_into(at, &mut raw);
    #[cfg(not(windows))]
    let ok = {
        // SAFETY: a description the test owns.
        unsafe { std::ptr::copy_nonoverlapping(at, raw.as_mut_ptr(), raw.len()) };
        true
    };
    if !ok {
        return None;
    }
    let words: Vec<u64> = raw
        .as_chunks::<8>()
        .0
        .iter()
        .map(|c| u64::from_le_bytes(*c))
        .collect();
    let header = Header {
        root: words[0] as usize,
        packet: words[1] as usize,
        packet_size: words[2] as usize,
        meta: words[3] as usize,
        meta_size: words[4] as usize,
    };
    if !pair(header.packet, header.packet_size) || !pair(header.meta, header.meta_size) {
        return None;
    }
    let shaders = words[5..]
        .chunks_exact(4)
        .map(|w| ShaderState {
            code: w[0] as usize,
            size: w[1] as usize,
            meta: w[2] as usize,
            meta_size: w[3] as usize,
        })
        .collect();
    Some((header, shaders))
}

fn empty(s: ShaderState) -> bool {
    s.code == 0 && s.size == 0 && s.meta == 0 && s.meta_size == 0
}

/// Only containers whose program part we know are handed to the shader path.
fn known(data: &[u8]) -> bool {
    use victory_shader::{Container, FourCC};
    if let Ok(c) = Container::parse(data) {
        return c.part(FourCC::DXIL).or(c.part(FourCC::ACCC)).is_some();
    }
    data.starts_with(b"FSPX") && victory_shader::native_programs(data).is_ok()
}

/// D3D12.X copies metadata but executes GPU instructions in place. Either may
/// hold a usable container; raw RDNA2 code without one is not made up into a
/// container here.
fn shader_bytes(s: ShaderState) -> Option<Vec<u8>> {
    let found = bytes(s.code, s.size)
        .filter(|b| known(b))
        .or_else(|| bytes(s.meta, s.meta_size).filter(|b| known(b)))?;
    if found.starts_with(b"FSPX") {
        pipeline::fspx_container(&found)
    } else {
        Some(found)
    }
}

fn bytecode(bytes: &Option<Vec<u8>>) -> Bytecode {
    match bytes {
        Some(v) => Bytecode {
            code: v.as_ptr(),
            size: v.len(),
        },
        None => Bytecode {
            code: std::ptr::null(),
            size: 0,
        },
    }
}

/// Returns whether a slot-0x218 description is the GDKX serialized-compute
/// form that this module can consume. The FFX/ACO form has the same byte size
/// on x64, so its pointer cannot be distinguished by layout alone. A usable,
/// known CS is the discriminator: raw RDNA2 code belongs to the FSPX handler
/// in `pipeline`, while a DXBC/ACCC/FSPX container is safe to route through
/// the GDKX deserializer.
pub(crate) fn serialized_compute_is_supported(desc: *const u8) -> bool {
    let Some((header, stages)) = state(desc, 1) else {
        return false;
    };
    if header.root == 0 {
        return false;
    }
    let [cs] = stages.as_slice() else {
        return false;
    };
    !empty(*cs) && shader_bytes(*cs).is_some()
}

/// Device method #57 (`0x1c8`).
pub(crate) extern "system" fn deserialize_graphics(
    this: This,
    desc: *const u8,
    iid: *const Iid,
    out: *mut This,
) -> HRESULT {
    if out.is_null() {
        return E_POINTER;
    }
    // SAFETY: the title passes room for one interface pointer.
    unsafe { *out = std::ptr::null() };
    if desc.is_null() || iid.is_null() {
        reject("null state or interface");
        return E_INVALIDARG;
    }
    // SAFETY: the title passes a GDKX description (tested by reading it).
    let Some((header, stages)) = state(desc, 7) else {
        reject("unreadable or inconsistent header");
        return E_NOTIMPL;
    };
    if header.root == 0 {
        reject("no root signature");
        return E_NOTIMPL;
    }
    let (mut vs, mut ps, ds, mut hs, mut gs) = (None, None, None, None, None);
    for (stage, s) in GRAPHICS_STAGES.into_iter().zip(stages) {
        if empty(s) {
            continue;
        }
        let Some(found) = shader_bytes(s) else {
            reject("an unusable shader");
            return E_NOTIMPL;
        };
        match stage {
            "vertex" => vs = Some(found),
            "pixel" => ps = Some(found),
            "hull" => hs = Some(found),
            "geometry" => gs = Some(found),
            _ => {} // export, load and fetch have no counterpart here
        }
    }
    if vs.is_none() || ps.is_none() {
        reject("no vertex and pixel shader");
        return E_NOTIMPL;
    }
    let head = GraphicsHead {
        root: header.root as This,
        stages: [
            bytecode(&vs),
            bytecode(&ps),
            bytecode(&ds),
            bytecode(&hs),
            bytecode(&gs),
        ],
    };
    pipeline::create_graphics(this, &head, iid, out)
}

/// Device method #67 (`0x218`), the console driver's compute form. The FFX
/// DLL's differently shaped path is dispatched by
/// [`pipeline::deserialize_compute_x`] after its format probe fails.
pub(crate) extern "system" fn deserialize_compute(
    this: This,
    desc: *const u8,
    iid: *const Iid,
    out: *mut This,
) -> HRESULT {
    if out.is_null() {
        return E_POINTER;
    }
    // SAFETY: the title passes room for one interface pointer.
    unsafe { *out = std::ptr::null() };
    if desc.is_null() || iid.is_null() {
        reject("null state or interface");
        return E_INVALIDARG;
    }
    // SAFETY: the title passes a GDKX description (tested by reading it).
    let Some((header, stages)) = state(desc, 1) else {
        reject("unreadable or inconsistent header");
        return E_NOTIMPL;
    };
    if header.root == 0 {
        reject("no root signature");
        return E_NOTIMPL;
    }
    let [cs] = stages.as_slice() else {
        return E_NOTIMPL;
    };
    let Some(found) = shader_bytes(*cs) else {
        reject("an unusable compute shader");
        return E_NOTIMPL;
    };
    let head = ComputeHead {
        root: header.root as This,
        stage: bytecode(&Some(found)),
    };
    pipeline::create_compute(this, &head, iid, out)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn put(at: usize, value: u32, data: &mut [u8]) {
        data[at..at + 4].copy_from_slice(&value.to_le_bytes());
    }

    fn container(part: &[u8]) -> Vec<u8> {
        let mut data = vec![0u8; 0x2c + part.len()];
        data[0..4].copy_from_slice(b"DXBC");
        put(0x14, 1, &mut data);
        put(0x18, data.len() as u32, &mut data);
        put(0x1c, 1, &mut data);
        put(0x20, 0x24, &mut data);
        data[0x24..0x28].copy_from_slice(b"ACCC");
        put(0x28, part.len() as u32, &mut data);
        data[0x2c..].copy_from_slice(part);
        data
    }

    fn fspx() -> Vec<u8> {
        let mut data = vec![0u8; 0x88];
        data[0..4].copy_from_slice(b"FSPX");
        put(4, 1, &mut data);
        put(8, 3, &mut data);
        put(12, data.len() as u32, &mut data);
        for (i, (kind, at, size)) in [(0u32, 0x40u32, 0x1cu32), (6, 0x60, 4), (7, 0x70, 0x18)]
            .into_iter()
            .enumerate()
        {
            let entry = 0x10 + 16 * i;
            put(entry, kind, &mut data);
            put(entry + 4, at, &mut data);
            put(entry + 8, size, &mut data);
        }
        for at in [0x4c, 0x4e, 0x50] {
            data[at..at + 2].copy_from_slice(&1u16.to_le_bytes());
        }
        put(0x64, 1, &mut data); // compute RSRC1: one VGPR granule
        data[0x60..0x64].copy_from_slice(&0xBF81_0000u32.to_le_bytes());
        put(0x70, 0x403, &mut data); // metadata marker
        put(0x78, 1, &mut data); // one code dword
        put(0x80, 1, &mut data); // one code dword
        data
    }

    #[test]
    fn gdk_offsets_are_read_without_dereferencing_pointers() {
        let mut desc = GraphicsState {
            header: Header {
                root: 0x111,
                packet: 0x222,
                packet_size: 0x10,
                meta: 0x333,
                meta_size: 0x20,
            },
            stages: [ShaderState::default(); 7],
        };
        desc.stages[0] = ShaderState {
            code: 0x444,
            size: 8,
            meta: 0x555,
            meta_size: 4,
        };
        desc.stages[6] = ShaderState {
            code: 0x666,
            size: 12,
            meta: 0,
            meta_size: 0,
        };
        let (header, stages) = state((&raw const desc).cast::<u8>(), 7).unwrap();
        assert_eq!(
            (header.root, header.packet, header.packet_size),
            (0x111, 0x222, 0x10)
        );
        assert_eq!((header.meta, header.meta_size), (0x333, 0x20));
        assert_eq!((stages[0].code, stages[0].size), (0x444, 8));
        assert_eq!((stages[6].code, stages[6].size), (0x666, 12));

        let compute = ComputeState {
            header: Header {
                root: 1,
                packet: 0,
                packet_size: 0,
                meta: 0,
                meta_size: 0,
            },
            stages: [ShaderState {
                code: 2,
                size: 3,
                meta: 0,
                meta_size: 0,
            }],
        };
        let (_, stages) = state((&raw const compute).cast::<u8>(), 1).unwrap();
        assert_eq!((stages[0].code, stages[0].size), (2, 3));
    }

    #[test]
    fn inconsistent_pairs_and_oversized_blobs_are_refused() {
        assert!(!pair(1, 0));
        assert!(!pair(0, 1));
        assert!(!pair(1, LIMIT + 1));
        assert!(pair(0, 0));
        assert!(pair(1, LIMIT));
        assert!(bytes(0, 8).is_none());
        assert!(bytes(1, LIMIT + 1).is_none());
        let desc = Header {
            root: 1,
            packet: 2,
            packet_size: 0,
            meta: 0,
            meta_size: 0,
        };
        assert!(state((&raw const desc).cast::<u8>(), 1).is_none());
    }

    #[test]
    fn only_known_shader_containers_are_taken() {
        let accc = container(b"native program");
        assert!(known(&accc));
        assert!(!known(&[0x55u8; 0x40]));
        assert!(known(&fspx()));
        let raw = fspx();
        assert!(shader_bytes(ShaderState {
            code: raw.as_ptr() as usize,
            size: raw.len(),
            meta: 0,
            meta_size: 0,
        })
        .is_some_and(|b| known(&b) && container_part_is_accc(&b)));
    }

    #[test]
    fn serialized_compute_probe_rejects_fspx_aco_layout_and_accepts_gdkx() {
        // A native FFX/ACO description uses the same number of qwords as the
        // GDKX form. Its raw program is deliberately not a container, so it
        // must fall through to pipeline::deserialize_compute_x.
        let raw = [0u8; 36];
        let aco = ComputeState {
            header: Header {
                root: 1,
                packet: 2,
                packet_size: 28,
                meta: 3,
                meta_size: 20,
            },
            stages: [ShaderState {
                code: raw.as_ptr() as usize,
                size: raw.len(),
                meta: 4,
                meta_size: 0x38,
            }],
        };
        assert!(!serialized_compute_is_supported((&raw const aco).cast()));

        let cs = container(b"native program");
        let gdkx = ComputeState {
            header: Header {
                root: 1,
                packet: 0,
                packet_size: 0,
                meta: 0,
                meta_size: 0,
            },
            stages: [ShaderState {
                code: cs.as_ptr() as usize,
                size: cs.len(),
                meta: 0,
                meta_size: 0,
            }],
        };
        assert!(serialized_compute_is_supported((&raw const gdkx).cast()));
    }

    fn container_part_is_accc(data: &[u8]) -> bool {
        use victory_shader::Container;
        Container::parse(data)
            .ok()
            .is_some_and(|c| c.part(victory_shader::FourCC::ACCC).is_some())
    }
}
