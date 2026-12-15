/* Runs ttsort's NEON int32 sort under the scalar NEON emulation and prints, per n, the comparator count and a hash of the comparator
 * sequence. A comparator is the unordered pair of values that one vector lane or one scalar compare-exchange compares. Values are a
 * permutation of 0..n-1, so a negative value is a complemented one (the descending kernels complement their input) and INT32_MAX is
 * padding; pairs with padding are dropped, and a vector lane that repeats an earlier lane's pair in the same instruction is dropped. */
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <limits.h>
#include "arm_neon.h"

volatile uint32_t ttsort_optblocker_32;
volatile uint64_t ttsort_optblocker_64;
void ttsort_neon_int32(int32_t *x, long long n);

FILE *trace_out;
static int32_t op_a[8], op_b[8];
static int op_n;
static uint64_t hash;
static long long count;
static int dump;

void trace_pair(int32_t a, int32_t b) { op_a[op_n] = a; op_b[op_n] = b; op_n++; }

void trace_flush(void) {
    int32_t lo[8], hi[8];
    int m = 0;
    for (int i = 0; i < op_n; i++) {
        int32_t a = op_a[i] < 0 ? ~op_a[i] : op_a[i];
        int32_t b = op_b[i] < 0 ? ~op_b[i] : op_b[i];
        if (a == INT32_MAX || b == INT32_MAX) continue;
        int32_t l = a < b ? a : b, h = a < b ? b : a;
        int dup = 0;
        for (int j = 0; j < m; j++) if (lo[j] == l && hi[j] == h) dup = 1;
        if (dup) continue;
        lo[m] = l; hi[m] = h; m++;
        uint32_t w[2] = {(uint32_t)l, (uint32_t)h};
        const unsigned char *p = (const unsigned char *)w;
        for (int k = 0; k < 8; k++) { hash ^= p[k]; hash *= 1099511628211ULL; }
        count++;
        if (dump) printf("%d %d\n", l, h);
    }
    op_n = 0;
}

static uint64_t rng_state;
static uint32_t next_u32(void) {
    rng_state ^= rng_state << 13; rng_state ^= rng_state >> 7; rng_state ^= rng_state << 17;
    return (uint32_t)(rng_state >> 32);
}

int main(int argc, char **argv) {
    long long from = atoll(argv[1]), to = argc > 2 ? atoll(argv[2]) : from;
    dump = argc > 3;
    for (long long n = from; n <= to; n++) {
        int32_t *x = malloc(sizeof *x * (size_t)(n + 4));
        for (long long i = 0; i < n; i++) x[i] = (int32_t)i;
        rng_state = 0x9E3779B97F4A7C15ULL ^ (uint64_t)n;
        for (long long i = n - 1; i > 0; i--) {
            long long j = (long long)(next_u32() % (uint32_t)(i + 1));
            int32_t t = x[i]; x[i] = x[j]; x[j] = t;
        }
        hash = 14695981039346656037ULL; count = 0; op_n = 0;
        ttsort_neon_int32(x, n);
        for (long long i = 0; i < n; i++) if (x[i] != i) { printf("UNSORTED n=%lld at %lld\n", n, i); return 1; }
        if (!dump) printf("%lld %lld %016llx\n", n, count, (unsigned long long)hash);
        free(x);
    }
    return 0;
}
