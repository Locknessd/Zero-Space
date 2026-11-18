// BOM extension to pinned livekit-ffi/v0.13.2. No protobuf layout changes.
use livekit::options::VideoPreset;
use std::sync::Mutex;

static CONFIG: Mutex<Option<(u32, u32, u32)>> = Mutex::new(None);

/// Configure the two lower layers. HIGH is the upstream VideoEncoding provided by Unity.
/// Return version 1 only when this process contains the extension and validates the profile.
#[no_mangle]
pub extern "C" fn livekit_bom_simulcast_v1(fps: u32, low_kbps: u32, medium_kbps: u32) -> u32 {
    if !(1..=60).contains(&fps) || low_kbps == 0 || medium_kbps <= low_kbps
        || medium_kbps > 10000 {
        return 0;
    }
    match CONFIG.lock() {
        Ok(mut settings) => {
            *settings = Some((fps, low_kbps, medium_kbps));
            1
        }
        Err(_) => 0,
    }
}

pub(crate) fn layers() -> Option<Vec<VideoPreset>> {
    let settings = CONFIG.lock().ok()?;
    let (fps, low_kbps, medium_kbps) = settings.as_ref().copied()?;
    Some(vec![
        VideoPreset::new(854, 480, u64::from(low_kbps) * 1000, f64::from(fps)),
        VideoPreset::new(1280, 720, u64::from(medium_kbps) * 1000, f64::from(fps)),
    ])
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn validates_and_sets_both_lower_layers() {
        assert_eq!(livekit_bom_simulcast_v1(61, 1400, 3500), 0);
        assert_eq!(livekit_bom_simulcast_v1(60, 3500, 1400), 0);
        assert_eq!(livekit_bom_simulcast_v1(60, 1400, 3500), 1);
        let values = layers().unwrap();
        assert_eq!((values[0].width, values[0].height), (854, 480));
        assert_eq!((values[1].width, values[1].height), (1280, 720));
        assert_eq!(values[0].encoding.max_bitrate, 1400000);
        assert_eq!(values[1].encoding.max_bitrate, 3500000);
        assert_eq!(values[0].encoding.max_framerate, 60.0);
        assert_eq!(values[1].encoding.max_framerate, 60.0);
    }
}
