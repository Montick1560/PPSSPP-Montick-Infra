import pathlib as p

def stage(rt):
    src=rt/'src'
    out=p.Path(__file__).resolve().parents[1]/'Lab/obj'
    out.mkdir(exist_ok=True, parents=True)
    np=(src/'hle/psp_hle_np_matching2.cpp').read_text(encoding='utf8')
    # Network workers only write host staging memory. Copy into the PSP on its CPU thread.
    assert np.count('g_rdram + (a & kAddrMask)')==1
    np=np.replace('g_rdram + (a & kAddrMask)','stage_slot(a)').replace('g_rdram = rdram;', '').replace('uint8_t* g_rdram = nullptr;', 'constexpr auto g_rdram = nullptr;')
    (out/'np2.cpp').write_text(np,encoding='utf8')
    return out
