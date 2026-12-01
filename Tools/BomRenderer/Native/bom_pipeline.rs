// Passive, allocation-free counters for the existing synchronous raw-frame FFI path.
use std::sync::atomic::{AtomicU64, Ordering::Relaxed};
use std::time::Instant;

static CONVERTED: AtomicU64 = AtomicU64::new(0);
static CONVERT_NS: AtomicU64 = AtomicU64::new(0);
static DISPATCHED: AtomicU64 = AtomicU64::new(0);
static DISPATCH_NS: AtomicU64 = AtomicU64::new(0);
static CONVERT_MAX: AtomicU64 = AtomicU64::new(0);
static DISPATCH_MAX: AtomicU64 = AtomicU64::new(0);

pub(crate) fn converted(start: Instant) {
    let ns = start.elapsed().as_nanos().min(u64::MAX as u128) as u64;
    CONVERT_NS.fetch_add(ns, Relaxed);
    CONVERT_MAX.fetch_max(ns, Relaxed);
    CONVERTED.fetch_add(1, Relaxed);
}

pub(crate) fn dispatched(start: Instant) {
    let ns = start.elapsed().as_nanos().min(u64::MAX as u128) as u64;
    DISPATCH_NS.fetch_add(ns, Relaxed);
    DISPATCH_MAX.fetch_max(ns, Relaxed);
    DISPATCHED.fetch_add(1, Relaxed);
}

#[no_mangle]
pub extern "C" fn livekit_bom_pipeline_metrics_v1() -> u32 {
    1
}

// Cumulative counters; means are computed from deltas by the consumer, never called per frame.
#[no_mangle]
pub extern "C" fn livekit_bom_pipeline_counter_v1(index: u32) -> u64 {
    match index {
        0 => CONVERTED.load(Relaxed),
        1 => CONVERT_NS.load(Relaxed),
        2 => DISPATCHED.load(Relaxed),
        3 => DISPATCH_NS.load(Relaxed),
        4 => CONVERT_MAX.load(Relaxed),
        5 => DISPATCH_MAX.load(Relaxed),
        _ => 0,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn exports_monotonic_counters() {
        let before = livekit_bom_pipeline_counter_v1(0);
        converted(Instant::now());
        dispatched(Instant::now());
        assert_eq!(livekit_bom_pipeline_metrics_v1(), 1);
        assert!(livekit_bom_pipeline_counter_v1(0) > before);
        assert!(livekit_bom_pipeline_counter_v1(2) > 0);
        assert_eq!(livekit_bom_pipeline_counter_v1(99), 0);
    }
}
