// [SwarmFast] arithmetic of the pull towards a point, 0x921DF0 with the curve lookup 0x8C4130 inlined. No game address, no
// Windows call: host-check.cpp runs it against a transcript of the game's x87 / SSE code.
//
// Exact only with the x87 unit on 24-bit precision and both units rounding to nearest (the caller checks). An x87 value
// has more exponent range than a float even then, so everything that could end near the ends of the float range
// (SwfPlain) goes back to the game's code.
#pragma once
#include <emmintrin.h>

struct SwfForce { const float* curve; int n; float range, kill; };  // +0, +4, +8, +0xC [verified]
enum { SWF_KILL = 0, SWF_OK = 1, SWF_ASK = -1 };                     // the game's al, or: run the game's code

static inline bool SwfPlain(__m128 v) {  // 0, or 2^-60 <= |v| < 2^60
    const unsigned b = (unsigned)_mm_cvtsi128_si32(_mm_castps_si128(v)) & 0x7FFFFFFFu;
    return b == 0 || b - 0x21800000u < 0x3C000000u;
}

static inline int SwfPull(const SwfForce* f, const float* v, float strength, float* out) {
    const __m128 zero = _mm_setzero_ps(), one = _mm_set_ss(1.0f);
    const __m128 x = _mm_load_ss(v), y = _mm_load_ss(v + 1), z = _mm_load_ss(v + 2);
    const __m128 d2 = _mm_add_ss(_mm_add_ss(_mm_mul_ss(x, x), _mm_mul_ss(y, y)), _mm_mul_ss(z, z));
    if (!_mm_comigt_ss(d2, zero)) return SWF_OK;  // on the point (or NaN): nothing added
    if (!SwfPlain(d2)) return SWF_ASK;
    const __m128 root = _mm_sqrt_ss(d2);
    const __m128 kill = _mm_load_ss(&f->kill);
    if (_mm_comigt_ss(kill, root)) return SWF_KILL;
    const int n = f->n;
    if ((unsigned)(n - 1) >= (1u << 20)) return SWF_ASK;
    const float* const c = f->curve;
    __m128 value;
    const __m128 inv = _mm_div_ss(one, root);
    if (n == 1) {
        value = _mm_load_ss(c);
    } else {
        __m128 t = _mm_div_ss(root, _mm_load_ss(&f->range));
        if (_mm_comigt_ss(t, one)) t = one;
        const __m128 at = _mm_mul_ss(_mm_cvtsi32_ss(zero, n - 1), t);
        if (!_mm_comige_ss(at, _mm_set_ss(9.5367431640625e-7f))) return SWF_ASK;  // 2^-20; also a negative or NaN position
        const int i = _mm_cvttss_si32(at);
        const __m128 frac = _mm_sub_ss(at, _mm_cvtsi32_ss(zero, i));
        value = _mm_load_ss(c + i);
        if (_mm_comigt_ss(frac, zero)) {
            const __m128 step = _mm_sub_ss(_mm_load_ss(c + i + 1), value);
            if (!SwfPlain(value) || !SwfPlain(step)) return SWF_ASK;
            value = _mm_add_ss(value, _mm_mul_ss(step, frac));
        }
    }
    const __m128 k = _mm_load_ss(&strength), s = _mm_mul_ss(value, k);
    if (!SwfPlain(s) || !SwfPlain(k)) return SWF_ASK;
    if (_mm_comieq_ss(s, zero) && !_mm_comieq_ss(value, zero) && !_mm_comieq_ss(k, zero)) return SWF_ASK;
    const __m128 ax = _mm_mul_ss(_mm_mul_ss(inv, x), s), ay = _mm_mul_ss(_mm_mul_ss(inv, y), s), az = _mm_mul_ss(_mm_mul_ss(inv, z), s);
    _mm_store_ss(out, _mm_add_ss(_mm_load_ss(out), ax));
    _mm_store_ss(out + 1, _mm_add_ss(_mm_load_ss(out + 1), ay));
    _mm_store_ss(out + 2, _mm_add_ss(_mm_load_ss(out + 2), az));
    return SWF_OK;
}
