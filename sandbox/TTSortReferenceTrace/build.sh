#!/bin/bash
# Builds ./trace, which prints the reference rows of TTSortTests: ttsort's NEON int32 sort run on x86 under the scalar NEON emulation in
# arm_neon.h, with every comparator traced. Pass the path of a ttsort checkout (https://github.com/sortforge/ttsort, version 0.1.0,
# commit 2599eecb4ef599f5db0377344bab6efe5ff1baf8):
#
#   bash build.sh /path/to/ttsort && ./work/trace 1 1100 && ./work/trace 4096
#
# Each output line is "n count hash"; a third argument prints the compared pairs instead. Run it on Linux or WSL with gcc, in a directory
# on the Linux file system.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
tt="$1"
mkdir -p "$here/work/src"
cd "$here/work"
cp "$tt/include/ttsort.h" .
for f in ttsort_internal.h ttsort_vpm.inc ttsort_merge.inc; do tr -d '\r' < "$tt/src/$f" > "src/$f"; done
# Keep the int32 path of ttsort_neon.c and build it on any target: drop the int64 VPM instance and its helpers and everything after the
# uint32 entries (float, 16-bit and the 128-bit SUPERCOP kernels), then close the #if.
tr -d '\r' < "$tt/src/ttsort_neon.c" | sed '2s/.*/#if 1/; 32,40d; 63,65d; 78,87d; 981,$d' > src/neon32.c
echo '#endif' >> src/neon32.c
# Trace the scalar compare-exchange as one comparator.
sed -i '/^static inline void ttsort_ct_minmax32(int32_t \*pa, int32_t \*pb) {$/a\    { extern void trace_pair(int32_t, int32_t); extern void trace_flush(void); trace_pair(*pa, *pb); trace_flush(); }' src/ttsort_internal.h
gcc -O1 -w -I"$here" -I. -Isrc -o trace "$here/trace.c" src/neon32.c
