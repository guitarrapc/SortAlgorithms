/* Scalar emulation of the NEON intrinsics that ttsort_neon.c's int32 path uses, for tracing on x86. */
#ifndef FAKE_ARM_NEON_H
#define FAKE_ARM_NEON_H
#include <stdint.h>
#include <string.h>
#include <stdio.h>

typedef union { int32_t i32[4]; uint32_t u32[4]; int64_t i64[2]; uint8_t u8[16]; int8_t i8[16]; } v128_t;
typedef v128_t int32x4_t;
typedef v128_t uint32x4_t;
typedef v128_t int64x2_t;
typedef v128_t uint64x2_t;
typedef v128_t uint8x16_t;
typedef v128_t int8x16_t;
typedef struct { int32_t i32[2]; } int32x2_t;

extern FILE *trace_out;
void trace_pair(int32_t a, int32_t b);
void trace_flush(void);

#define vreinterpretq_s32_s8(v) (v)
#define vreinterpretq_s8_s32(v) (v)
#define vreinterpretq_s32_s64(v) (v)
#define vreinterpretq_s64_s32(v) (v)
#define vreinterpretq_u32_s32(v) (v)
#define vreinterpretq_s32_u32(v) (v)

static inline v128_t vld1q_s32(const int32_t *p) { v128_t r; memcpy(r.i32, p, 16); return r; }
static inline void vst1q_s32(int32_t *p, v128_t v) { memcpy(p, v.i32, 16); }
static inline v128_t vld1q_u32(const uint32_t *p) { v128_t r; memcpy(r.u32, p, 16); return r; }
static inline void vst1q_u32(uint32_t *p, v128_t v) { memcpy(p, v.u32, 16); }
static inline v128_t vld1q_u8(const uint8_t *p) { v128_t r; memcpy(r.u8, p, 16); return r; }
static inline v128_t vaddq_u8(v128_t a, v128_t b) { v128_t r; for (int i = 0; i < 16; i++) r.u8[i] = (uint8_t)(a.u8[i] + b.u8[i]); return r; }
static inline v128_t vsubq_u8(v128_t a, v128_t b) { v128_t r; for (int i = 0; i < 16; i++) r.u8[i] = (uint8_t)(a.u8[i] - b.u8[i]); return r; }
static inline v128_t vdupq_n_u8(uint8_t x) { v128_t r; memset(r.u8, x, 16); return r; }
static inline v128_t vdupq_n_s32(int32_t x) { v128_t r; for (int i = 0; i < 4; i++) r.i32[i] = x; return r; }
static inline v128_t vdupq_n_u32(uint32_t x) { v128_t r; for (int i = 0; i < 4; i++) r.u32[i] = x; return r; }
static inline v128_t vqtbl1q_s8(v128_t t, v128_t idx) { v128_t r; for (int i = 0; i < 16; i++) r.u8[i] = idx.u8[i] < 16 ? t.u8[idx.u8[i]] : 0; return r; }
static inline v128_t vcltq_s32(v128_t a, v128_t b) { v128_t r; for (int i = 0; i < 4; i++) r.u32[i] = a.i32[i] < b.i32[i] ? 0xFFFFFFFFu : 0; return r; }
static inline v128_t vbslq_s32(v128_t m, v128_t a, v128_t b) { v128_t r; for (int i = 0; i < 4; i++) r.u32[i] = (m.u32[i] & a.u32[i]) | (~m.u32[i] & b.u32[i]); return r; }
static inline v128_t vaddq_s32(v128_t a, v128_t b) { v128_t r; for (int i = 0; i < 4; i++) r.i32[i] = a.i32[i] + b.i32[i]; return r; }
static inline v128_t veorq_u32(v128_t a, v128_t b) { v128_t r; for (int i = 0; i < 4; i++) r.u32[i] = a.u32[i] ^ b.u32[i]; return r; }
static inline v128_t vmvnq_s32(v128_t a) { v128_t r; for (int i = 0; i < 4; i++) r.i32[i] = ~a.i32[i]; return r; }

/* Every comparator lane is traced once, at vminq: ttsort always pairs vminq and vmaxq on the same operands. */
static inline v128_t vminq_s32(v128_t a, v128_t b) {
    v128_t r;
    for (int i = 0; i < 4; i++) { trace_pair(a.i32[i], b.i32[i]); r.i32[i] = a.i32[i] < b.i32[i] ? a.i32[i] : b.i32[i]; }
    trace_flush();
    return r;
}
static inline v128_t vmaxq_s32(v128_t a, v128_t b) { v128_t r; for (int i = 0; i < 4; i++) r.i32[i] = a.i32[i] > b.i32[i] ? a.i32[i] : b.i32[i]; return r; }

static inline v128_t vrev64q_s32(v128_t v) { v128_t r = {{v.i32[1], v.i32[0], v.i32[3], v.i32[2]}}; return r; }
static inline v128_t vextq_s32_(v128_t a, v128_t b, int k) { int32_t t[8]; memcpy(t, a.i32, 16); memcpy(t + 4, b.i32, 16); v128_t r; memcpy(r.i32, t + k, 16); return r; }
#define vextq_s32(a, b, k) vextq_s32_((a), (b), (k))
static inline int32x2_t vget_low_s32(v128_t v) { int32x2_t r = {{v.i32[0], v.i32[1]}}; return r; }
static inline int32x2_t vget_high_s32(v128_t v) { int32x2_t r = {{v.i32[2], v.i32[3]}}; return r; }
static inline v128_t vcombine_s32(int32x2_t a, int32x2_t b) { v128_t r = {{a.i32[0], a.i32[1], b.i32[0], b.i32[1]}}; return r; }
static inline int32x2_t vtrn1_s32(int32x2_t a, int32x2_t b) { int32x2_t r = {{a.i32[0], b.i32[0]}}; return r; }
static inline v128_t vtrn1q_s32(v128_t a, v128_t b) { v128_t r = {{a.i32[0], b.i32[0], a.i32[2], b.i32[2]}}; return r; }
static inline v128_t vtrn2q_s32(v128_t a, v128_t b) { v128_t r = {{a.i32[1], b.i32[1], a.i32[3], b.i32[3]}}; return r; }
static inline v128_t vzip1q_s32(v128_t a, v128_t b) { v128_t r = {{a.i32[0], b.i32[0], a.i32[1], b.i32[1]}}; return r; }
static inline v128_t vzip2q_s32(v128_t a, v128_t b) { v128_t r = {{a.i32[2], b.i32[2], a.i32[3], b.i32[3]}}; return r; }
static inline v128_t vzip1q_s64(v128_t a, v128_t b) { v128_t r; r.i64[0] = a.i64[0]; r.i64[1] = b.i64[0]; return r; }
static inline v128_t vzip2q_s64(v128_t a, v128_t b) { v128_t r; r.i64[0] = a.i64[1]; r.i64[1] = b.i64[1]; return r; }
#define vgetq_lane_s32(v, k) ((v).i32[(k)])
static inline v128_t vsetq_lane_s32_(int32_t x, v128_t v, int k) { v.i32[k] = x; return v; }
#define vsetq_lane_s32(x, v, k) vsetq_lane_s32_((x), (v), (k))
#endif
