//! A video's pictures as H.264 takes them, and a video written and read back by the platform's own
//! decoders: Media Foundation's on Windows, AVFoundation's on macOS, GStreamer's on Linux.

use super::{Matrix, Quality, SoundSpec, VideoSpec, bitrate, nv12};
use crate::error::AbyssError;

/// A picture `width` by `height`, each pixel `color`.
fn flat(width: u32, height: u32, color: [u8; 3]) -> Vec<u8> {
    (0..width * height).flat_map(|_| [color[0], color[1], color[2], 255]).collect()
}

/// BT.709's numbers and BT.601's in video's range: black 16, white 235 with no color in either,
/// red, green and blue as each standard says - BT.709's red 63, 102, 240, BT.601's 81, 90, 240 -
/// and a color the average of each two by two.
#[test]
fn a_picture_is_brightness_and_color_in_bt709s_numbers_or_bt601s() {
    let mut out = Vec::new();
    for (matrix, color, want) in [
        (Matrix::Bt709, [0, 0, 0], [16, 128, 128]),
        (Matrix::Bt709, [255, 255, 255], [235, 128, 128]),
        (Matrix::Bt709, [255, 0, 0], [63, 102, 240]),
        (Matrix::Bt709, [0, 255, 0], [173, 42, 26]),
        (Matrix::Bt709, [0, 0, 255], [32, 240, 118]),
        (Matrix::Bt601, [0, 0, 0], [16, 128, 128]),
        (Matrix::Bt601, [255, 255, 255], [235, 128, 128]),
        (Matrix::Bt601, [255, 0, 0], [81, 90, 240]),
        (Matrix::Bt601, [0, 255, 0], [145, 54, 34]),
        (Matrix::Bt601, [0, 0, 255], [41, 240, 110]),
    ] {
        nv12(&flat(4, 2, color), 16, 4, 2, matrix, &mut out);
        assert_eq!(out.len(), 4 * 2 * 3 / 2);
        assert!(out[..8].iter().all(|&y| y == want[0]), "{color:?}: {out:?}");
        assert_eq!(&out[8..], &[want[1], want[2], want[1], want[2]], "{matrix:?} {color:?}");
    }

    // Black and white halves of each two by two: gray brightness each, no color between them.
    let checker: Vec<u8> = (0..4)
        .flat_map(|at| if at % 2 == 0 { [0, 0, 0, 255] } else { [255, 255, 255, 255] })
        .collect();
    nv12(&checker, 8, 2, 2, Matrix::Bt709, &mut out);
    assert_eq!(out, [16, 235, 16, 235, 128, 128]);

    // A wider stride than the picture: what is past its width is not read.
    let mut wide = flat(2, 2, [255, 255, 255]);
    wide.splice(8..8, [9; 8]);
    wide.extend([9; 8]);
    nv12(&wide, 16, 2, 2, Matrix::Bt709, &mut out);
    assert_eq!(out, [235, 235, 235, 235, 128, 128]);
}

/// A picture's time is its number over the rate, in Media Foundation's hundreds of nanoseconds, and
/// adds up with no drift; a spec that cannot be made is refused, and a quality is bits a pixel.
#[test]
fn a_video_is_timed_by_its_pictures_and_refused_where_it_cannot_be_made() {
    let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };
    assert_eq!(spec.time_of(0), (0, 333_333));
    assert_eq!(spec.time_of(1), (333_333, 333_333));
    assert_eq!(spec.time_of(2), (666_666, 333_334));
    let total: i64 = (0..30).map(|at| spec.time_of(at).1).sum();
    assert_eq!(total, 10_000_000, "a second of pictures is a second");
    spec.check().unwrap();
    assert_eq!(spec.matrix(), Matrix::Bt601, "below HD, BT.601's");
    assert_eq!(
        VideoSpec { width: 1280, height: 720, ..spec }.matrix(),
        Matrix::Bt709,
        "HD, BT.709's"
    );
    assert_eq!(VideoSpec { width: 1280, height: 718, ..spec }.matrix(), Matrix::Bt601);

    for refused in [
        VideoSpec { width: 63, ..spec },
        VideoSpec { height: 0, ..spec },
        VideoSpec { fps: 0, ..spec },
        VideoSpec { fps: 241, ..spec },
        VideoSpec { bitrate: 0, ..spec },
    ] {
        assert!(matches!(refused.check(), Err(AbyssError::InvalidRecording(_))), "{refused:?}");
    }
    assert!(SoundSpec { rate: 48_000 }.check().is_ok());
    assert!(matches!(SoundSpec { rate: 22_050 }.check(), Err(AbyssError::InvalidRecording(_))));

    assert_eq!(bitrate(1920, 1080, 60, Quality::Medium), 12_441_600);
    assert_eq!(bitrate(1920, 1080, 60, Quality::High), 24_883_200);
    assert_eq!(bitrate(64, 48, 30, Quality::Low), 1_000_000, "a million at least");
}

#[cfg(windows)]
pub(in crate::record) mod windows_encoders {
    use std::path::{Path, PathBuf};

    use windows::Win32::Media::MediaFoundation::{
        IMFSourceReader, MF_MT_AUDIO_BITS_PER_SAMPLE, MF_MT_DEFAULT_STRIDE, MF_MT_FRAME_SIZE,
        MF_MT_MAJOR_TYPE, MF_MT_SUBTYPE, MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING,
        MF_SOURCE_READER_FIRST_AUDIO_STREAM, MF_SOURCE_READER_FIRST_VIDEO_STREAM,
        MF_SOURCE_READERF_ENDOFSTREAM, MFAudioFormat_PCM, MFMediaType_Audio, MFMediaType_Video,
        MFVideoFormat_RGB32,
    };
    use windows::core::HSTRING;

    use super::super::{SoundSpec, VideoSpec, VideoWriter};
    use super::flat;
    use crate::error::AbyssError;
    use crate::media_foundation::Started;

    fn folder(name: &str) -> PathBuf {
        let root = std::env::temp_dir().join(format!("abyss-record-{name}"));
        let _ = std::fs::remove_dir_all(&root);
        std::fs::create_dir_all(&root).unwrap();
        root
    }

    /// A picture `width` by `height`: its top half `top`, its bottom half `bottom`.
    fn halves(width: u32, height: u32, top: [u8; 3], bottom: [u8; 3]) -> Vec<u8> {
        let mut picture = flat(width, height / 2, top);
        picture.extend(flat(width, height / 2, bottom));
        picture
    }

    /// What a video holds, read back by Media Foundation's own decoders: each picture's time and
    /// the color a quarter and three quarters down its middle, and how many frames of sound it has
    /// and how loud they are, as the root of their mean square.
    pub(in crate::record) struct Read {
        pub(in crate::record) pictures: Vec<(i64, [u8; 3], [u8; 3])>,
        pub(in crate::record) frames: u64,
        pub(in crate::record) loudness: f64,
    }

    pub(in crate::record) fn read_back(path: &Path) -> Read {
        let started = Started::new().unwrap();
        let mf = started.functions;
        let attributes = mf.attributes(1).unwrap();
        // SAFETY: test calls on objects alive for them.
        unsafe { attributes.SetUINT32(&MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1).unwrap() };
        let reader = mf.source_reader(&HSTRING::from(path), &attributes).unwrap();

        let video = MF_SOURCE_READER_FIRST_VIDEO_STREAM.0 as u32;
        let audio = MF_SOURCE_READER_FIRST_AUDIO_STREAM.0 as u32;
        let wanted = mf.media_type().unwrap();
        // SAFETY: as above.
        unsafe {
            wanted.SetGUID(&MF_MT_MAJOR_TYPE, &MFMediaType_Video).unwrap();
            wanted.SetGUID(&MF_MT_SUBTYPE, &MFVideoFormat_RGB32).unwrap();
            reader.SetCurrentMediaType(video, None, &wanted).unwrap();
        }
        // SAFETY: as above.
        let has_sound = unsafe { reader.GetNativeMediaType(audio, 0) }.is_ok();
        if has_sound {
            let pcm = mf.media_type().unwrap();
            // SAFETY: as above.
            unsafe {
                pcm.SetGUID(&MF_MT_MAJOR_TYPE, &MFMediaType_Audio).unwrap();
                pcm.SetGUID(&MF_MT_SUBTYPE, &MFAudioFormat_PCM).unwrap();
                pcm.SetUINT32(&MF_MT_AUDIO_BITS_PER_SAMPLE, 16).unwrap();
                reader.SetCurrentMediaType(audio, None, &pcm).unwrap();
            }
        }

        // SAFETY: as above.
        let shown = unsafe { reader.GetCurrentMediaType(video).unwrap() };
        // SAFETY: as above.
        let size = unsafe { shown.GetUINT64(&MF_MT_FRAME_SIZE).unwrap() };
        let (width, height) = ((size >> 32) as usize, (size & 0xffff_ffff) as usize);
        // RGB32's rows go up the picture unless its type says a stride of its own.
        // SAFETY: as above.
        let stride = unsafe { shown.GetUINT32(&MF_MT_DEFAULT_STRIDE) }
            .map_or(-((width * 4) as i64), |stride| i64::from(stride as i32));

        let mut pictures = Vec::new();
        while let Some((time, bytes)) = next(&reader, video) {
            let at = |y: usize| {
                let row = if stride < 0 { height - 1 - y } else { y };
                let i = row * stride.unsigned_abs() as usize + (width / 2) * 4;
                [bytes[i + 2], bytes[i + 1], bytes[i]]
            };
            pictures.push((time, at(height / 4), at(height * 3 / 4)));
        }

        let (mut frames, mut squares) = (0u64, 0f64);
        while has_sound && let Some((_, bytes)) = next(&reader, audio) {
            for sample in bytes.as_chunks::<2>().0 {
                let value = f64::from(i16::from_le_bytes(*sample)) / 32768.0;
                squares += value * value;
            }
            frames += bytes.len() as u64 / 4;
        }
        let loudness = if frames == 0 { 0.0 } else { (squares / (frames * 2) as f64).sqrt() };
        Read { pictures, frames, loudness }
    }

    /// The next sample of `stream` and its time, its bytes whole; none at the stream's end.
    fn next(reader: &IMFSourceReader, stream: u32) -> Option<(i64, Vec<u8>)> {
        loop {
            let (mut flags, mut time, mut sample) = (0u32, 0i64, None);
            // SAFETY: as above.
            unsafe {
                reader
                    .ReadSample(
                        stream,
                        0,
                        None,
                        Some(&raw mut flags),
                        Some(&raw mut time),
                        Some(&raw mut sample),
                    )
                    .unwrap();
            }
            if flags & MF_SOURCE_READERF_ENDOFSTREAM.0 as u32 != 0 {
                return None;
            }
            let Some(sample) = sample else { continue };
            // SAFETY: as above.
            let buffer = unsafe { sample.ConvertToContiguousBuffer().unwrap() };
            let (mut at, mut length) = (core::ptr::null_mut(), 0u32);
            // SAFETY: as above; the bytes copied out while it is locked.
            let bytes = unsafe {
                buffer.Lock(&raw mut at, None, Some(&raw mut length)).unwrap();
                let bytes = core::slice::from_raw_parts(at, length as usize).to_vec();
                buffer.Unlock().unwrap();
                bytes
            };
            return Some((time, bytes));
        }
    }

    pub(in crate::record) fn near(got: [u8; 3], want: [u8; 3], within: u8) -> bool {
        got.iter().zip(want).all(|(got, want)| got.abs_diff(want) <= within)
    }

    /// A video is written as H.264 in an MP4 that Windows reads back: each picture there, in order,
    /// a thirtieth of a second apart, the right way up and in the colors drawn.
    #[test]
    fn a_video_is_written_with_its_pictures_in_order_and_their_colors() {
        let root = folder("pictures");
        let path = root.join("pictures.mp4");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 2_000_000 };

        let mut writer = VideoWriter::create(&path, spec, None).unwrap();
        for at in 0..30 {
            let picture = if at < 15 {
                halves(64, 48, [255, 0, 0], [0, 0, 255])
            } else {
                halves(64, 48, [0, 255, 0], [255, 255, 255])
            };
            writer.picture(&picture, 64 * 4).unwrap();
        }
        assert_eq!(writer.pictures(), 30);
        writer.finish().unwrap();

        let read = read_back(&path);
        assert_eq!(read.pictures.len(), 30);
        for (at, (time, top, bottom)) in read.pictures.iter().enumerate() {
            assert!((time - spec.time_of(at as u64).0).abs() <= 1, "picture {at} at {time}");
            let (want_top, want_bottom) =
                if at < 15 { ([255, 0, 0], [0, 0, 255]) } else { ([0, 255, 0], [255, 255, 255]) };
            assert!(near(*top, want_top, 24), "picture {at}'s top: {top:?}");
            assert!(near(*bottom, want_bottom, 24), "picture {at}'s bottom: {bottom:?}");
        }
        let _ = std::fs::remove_dir_all(&root);
    }

    /// A video's sound is kept beside its pictures as AAC: a second of a tone is a second of sound,
    /// as loud as it was given.
    #[test]
    fn a_videos_sound_is_kept_beside_its_pictures() {
        let root = folder("sound");
        let path = root.join("sound.mp4");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };

        let mut writer =
            VideoWriter::create(&path, spec, Some(SoundSpec { rate: 48_000 })).unwrap();
        let gray = flat(64, 48, [128, 128, 128]);
        for at in 0..30u32 {
            writer.picture(&gray, 64 * 4).unwrap();
            let tone: Vec<[f32; 2]> = (at * 1600..(at + 1) * 1600)
                .map(|frame| {
                    let value =
                        0.5 * (frame as f32 * 440.0 * core::f32::consts::TAU / 48_000.0).sin();
                    [value, value]
                })
                .collect();
            writer.sound(&tone).unwrap();
        }
        writer.finish().unwrap();

        let read = read_back(&path);
        assert_eq!(read.pictures.len(), 30);
        assert!(read.frames.abs_diff(48_000) <= 2_048, "{} frames of sound", read.frames);
        let want = 0.5 / core::f64::consts::SQRT_2;
        assert!((read.loudness - want).abs() < want * 0.2, "as loud as {}", read.loudness);
        let _ = std::fs::remove_dir_all(&root);
    }

    /// What cannot be written is refused, saying why: a spec it cannot be made at, a folder that
    /// is not there, a picture short of its bytes, and a video given no pictures.
    #[test]
    fn what_cannot_be_written_is_refused() {
        let root = folder("refused");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };
        let refused = |result: Result<(), AbyssError>| {
            assert!(matches!(result, Err(AbyssError::InvalidRecording(_))), "{result:?}");
        };

        refused(
            VideoWriter::create(&root.join("a.mp4"), VideoSpec { width: 63, ..spec }, None)
                .map(drop),
        );
        refused(
            VideoWriter::create(&root.join("b.mp4"), spec, Some(SoundSpec { rate: 8_000 }))
                .map(drop),
        );
        refused(VideoWriter::create(&root.join("none").join("c.mp4"), spec, None).map(drop));

        let mut writer = VideoWriter::create(&root.join("d.mp4"), spec, None).unwrap();
        refused(writer.picture(&[0; 16], 64 * 4));
        refused(writer.finish());
        let _ = std::fs::remove_dir_all(&root);
    }
}

#[cfg(target_os = "macos")]
pub(in crate::record) mod macos_encoders {
    use std::path::{Path, PathBuf};
    use std::ptr::NonNull;

    use objc2::rc::Retained;
    use objc2_av_foundation::{
        AVAssetReader, AVAssetReaderTrackOutput, AVMediaTypeAudio, AVMediaTypeVideo, AVURLAsset,
    };
    use objc2_avf_audio::{
        AVFormatIDKey, AVLinearPCMBitDepthKey, AVLinearPCMIsBigEndianKey, AVLinearPCMIsFloatKey,
        AVLinearPCMIsNonInterleaved,
    };
    use objc2_core_audio_types::kAudioFormatLinearPCM;
    use objc2_core_media::CMSampleBuffer;
    use objc2_core_video::{
        CVPixelBufferGetBaseAddress, CVPixelBufferGetBytesPerRow, CVPixelBufferGetHeight,
        CVPixelBufferGetWidth, CVPixelBufferLockBaseAddress, CVPixelBufferLockFlags,
        CVPixelBufferUnlockBaseAddress, kCVPixelBufferPixelFormatTypeKey,
        kCVPixelFormatType_32BGRA,
    };
    use objc2_foundation::{NSNumber, NSString, NSURL};

    use super::super::avfoundation::{bridged, name, settings};
    use super::super::{SoundSpec, VideoSpec, VideoWriter};
    use super::flat;
    use crate::error::AbyssError;

    fn folder(name: &str) -> PathBuf {
        let root = std::env::temp_dir().join(format!("abyss-record-{name}"));
        let _ = std::fs::remove_dir_all(&root);
        std::fs::create_dir_all(&root).unwrap();
        root
    }

    /// A picture `width` by `height`: its top half `top`, its bottom half `bottom`.
    fn halves(width: u32, height: u32, top: [u8; 3], bottom: [u8; 3]) -> Vec<u8> {
        let mut picture = flat(width, height / 2, top);
        picture.extend(flat(width, height / 2, bottom));
        picture
    }

    /// What a video holds, read back by AVFoundation's own decoders: each picture's time, in
    /// hundreds of nanoseconds as on Windows, and the color a quarter and three quarters down its
    /// middle, and how many frames of sound it has and how loud they are, as the root of their mean
    /// square.
    pub(in crate::record) struct Read {
        pub(in crate::record) pictures: Vec<(i64, [u8; 3], [u8; 3])>,
        pub(in crate::record) frames: u64,
        pub(in crate::record) loudness: f64,
    }

    pub(in crate::record) fn read_back(path: &Path) -> Read {
        let url = NSURL::fileURLWithPath(&NSString::from_str(path.to_str().unwrap()));
        // SAFETY: test calls on objects alive for them, with settings of the types AVFoundation's
        // documentation gives each.
        let asset = unsafe { AVURLAsset::URLAssetWithURL_options(&url, None) };

        // SAFETY: as above.
        let bgra = unsafe {
            settings(&[(
                bridged(kCVPixelBufferPixelFormatTypeKey),
                &NSNumber::new_u32(kCVPixelFormatType_32BGRA),
            )])
        };
        let mut pictures = Vec::new();
        // SAFETY: as above.
        let video = unsafe { name(AVMediaTypeVideo) }.unwrap();
        for sample in samples(&asset, video, &bgra) {
            // SAFETY: as above; the pixels read while the buffer is locked.
            unsafe {
                let time = sample.presentation_time_stamp();
                let time = time.value * 10_000_000 / i64::from(time.timescale);
                let Some(image) = sample.image_buffer() else { continue };
                CVPixelBufferLockBaseAddress(&image, CVPixelBufferLockFlags::ReadOnly);
                let (width, height) =
                    (CVPixelBufferGetWidth(&image), CVPixelBufferGetHeight(&image));
                let row = CVPixelBufferGetBytesPerRow(&image);
                let bytes = core::slice::from_raw_parts(
                    CVPixelBufferGetBaseAddress(&image).cast::<u8>(),
                    row * height,
                );
                let at = |y: usize| {
                    let i = y * row + (width / 2) * 4;
                    [bytes[i + 2], bytes[i + 1], bytes[i]]
                };
                pictures.push((time, at(height / 4), at(height * 3 / 4)));
                CVPixelBufferUnlockBaseAddress(&image, CVPixelBufferLockFlags::ReadOnly);
            }
        }

        // SAFETY: as above.
        let pcm = unsafe {
            settings(&[
                (name(AVFormatIDKey).unwrap(), &NSNumber::new_u32(kAudioFormatLinearPCM)),
                (name(AVLinearPCMBitDepthKey).unwrap(), &NSNumber::new_u32(16)),
                (name(AVLinearPCMIsFloatKey).unwrap(), &NSNumber::new_bool(false)),
                (name(AVLinearPCMIsBigEndianKey).unwrap(), &NSNumber::new_bool(false)),
                (name(AVLinearPCMIsNonInterleaved).unwrap(), &NSNumber::new_bool(false)),
            ])
        };
        let (mut frames, mut squares) = (0u64, 0f64);
        // SAFETY: as above.
        let audio = unsafe { name(AVMediaTypeAudio) }.unwrap();
        for sample in samples(&asset, audio, &pcm) {
            // SAFETY: as above; the bytes copied out of the sample's block.
            let bytes = unsafe {
                let Some(block) = sample.data_buffer() else { continue };
                let mut bytes = vec![0u8; block.data_length()];
                let length = bytes.len();
                block.copy_data_bytes(0, length, NonNull::from(bytes.as_mut_slice()).cast());
                bytes
            };
            for pair in bytes.as_chunks::<2>().0 {
                let value = f64::from(i16::from_le_bytes(*pair)) / 32768.0;
                squares += value * value;
            }
            frames += bytes.len() as u64 / 4;
        }
        let loudness = if frames == 0 { 0.0 } else { (squares / (frames * 2) as f64).sqrt() };
        Read { pictures, frames, loudness }
    }

    /// Every sample of the asset's first track of `kind`, decoded as `wanted` says, in order; none
    /// where it has no such track.
    fn samples(
        asset: &AVURLAsset,
        kind: &NSString,
        wanted: &objc2_foundation::NSDictionary<NSString, objc2::runtime::AnyObject>,
    ) -> Vec<Retained<CMSampleBuffer>> {
        // SAFETY: as above.
        unsafe {
            #[allow(deprecated, reason = "a test's file, read at once off the main thread")]
            let tracks = asset.tracksWithMediaType(kind);
            let Some(track) = tracks.firstObject() else {
                return Vec::new();
            };
            let reader = AVAssetReader::assetReaderWithAsset_error(asset).unwrap();
            let output = AVAssetReaderTrackOutput::assetReaderTrackOutputWithTrack_outputSettings(
                &track,
                Some(wanted),
            );
            reader.addOutput(&output);
            assert!(reader.startReading(), "{:?}", reader.error());
            core::iter::from_fn(|| output.copyNextSampleBuffer()).collect()
        }
    }

    pub(in crate::record) fn near(got: [u8; 3], want: [u8; 3], within: u8) -> bool {
        got.iter().zip(want).all(|(got, want)| got.abs_diff(want) <= within)
    }

    /// A video is written as H.264 in an MP4 that macOS reads back: each picture there, in order,
    /// a thirtieth of a second apart, the right way up and in the colors drawn.
    #[test]
    fn a_video_is_written_with_its_pictures_in_order_and_their_colors() {
        let root = folder("pictures");
        let path = root.join("pictures.mp4");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 2_000_000 };

        let mut writer = VideoWriter::create(&path, spec, None).unwrap();
        for at in 0..30 {
            let picture = if at < 15 {
                halves(64, 48, [255, 0, 0], [0, 0, 255])
            } else {
                halves(64, 48, [0, 255, 0], [255, 255, 255])
            };
            writer.picture(&picture, 64 * 4).unwrap();
        }
        assert_eq!(writer.pictures(), 30);
        writer.finish().unwrap();

        let read = read_back(&path);
        assert_eq!(read.pictures.len(), 30);
        for (at, (time, top, bottom)) in read.pictures.iter().enumerate() {
            assert!((time - spec.time_of(at as u64).0).abs() <= 1, "picture {at} at {time}");
            let (want_top, want_bottom) =
                if at < 15 { ([255, 0, 0], [0, 0, 255]) } else { ([0, 255, 0], [255, 255, 255]) };
            assert!(near(*top, want_top, 24), "picture {at}'s top: {top:?}");
            assert!(near(*bottom, want_bottom, 24), "picture {at}'s bottom: {bottom:?}");
        }
        let _ = std::fs::remove_dir_all(&root);
    }

    /// A video's sound is kept beside its pictures as AAC: a second of a tone is a second of sound,
    /// as loud as it was given.
    #[test]
    fn a_videos_sound_is_kept_beside_its_pictures() {
        let root = folder("sound");
        let path = root.join("sound.mp4");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };

        let mut writer =
            VideoWriter::create(&path, spec, Some(SoundSpec { rate: 48_000 })).unwrap();
        let gray = flat(64, 48, [128, 128, 128]);
        for at in 0..30u32 {
            writer.picture(&gray, 64 * 4).unwrap();
            let tone: Vec<[f32; 2]> = (at * 1600..(at + 1) * 1600)
                .map(|frame| {
                    let value =
                        0.5 * (frame as f32 * 440.0 * core::f32::consts::TAU / 48_000.0).sin();
                    [value, value]
                })
                .collect();
            writer.sound(&tone).unwrap();
        }
        writer.finish().unwrap();

        let read = read_back(&path);
        assert_eq!(read.pictures.len(), 30);
        assert!(read.frames.abs_diff(48_000) <= 2_048, "{} frames of sound", read.frames);
        let want = 0.5 / core::f64::consts::SQRT_2;
        assert!((read.loudness - want).abs() < want * 0.2, "as loud as {}", read.loudness);
        let _ = std::fs::remove_dir_all(&root);
    }

    /// Pictures are taken where the sound stops coming, and sound where it comes all at once:
    /// neither waits for the other, as AVFoundation would have it wait were they not said to come
    /// in real time - three seconds of pictures after a thirtieth of a second of sound, and the
    /// three seconds of sound after them.
    #[test]
    fn pictures_and_sound_are_taken_however_far_apart_they_come() {
        let root = folder("apart");
        let path = root.join("apart.mp4");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };

        let mut writer =
            VideoWriter::create(&path, spec, Some(SoundSpec { rate: 48_000 })).unwrap();
        let gray = flat(64, 48, [128, 128, 128]);
        writer.sound(&[[0.25; 2]; 1_600]).unwrap();
        for _ in 0..90 {
            writer.picture(&gray, 64 * 4).unwrap();
        }
        writer.sound(&vec![[0.25; 2]; 144_000]).unwrap();
        writer.finish().unwrap();

        let read = read_back(&path);
        assert_eq!(read.pictures.len(), 90);
        assert!(read.frames.abs_diff(145_600) <= 2_048, "{} frames of sound", read.frames);
        let _ = std::fs::remove_dir_all(&root);
    }

    /// What cannot be written is refused, saying why: a spec it cannot be made at, a folder that
    /// is not there, a picture short of its bytes, and a video given no pictures.
    #[test]
    fn what_cannot_be_written_is_refused() {
        let root = folder("refused");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };
        let refused = |result: Result<(), AbyssError>| {
            assert!(matches!(result, Err(AbyssError::InvalidRecording(_))), "{result:?}");
        };

        refused(
            VideoWriter::create(&root.join("a.mp4"), VideoSpec { width: 63, ..spec }, None)
                .map(drop),
        );
        refused(
            VideoWriter::create(&root.join("b.mp4"), spec, Some(SoundSpec { rate: 8_000 }))
                .map(drop),
        );
        refused(VideoWriter::create(&root.join("none").join("c.mp4"), spec, None).map(drop));

        let mut writer = VideoWriter::create(&root.join("d.mp4"), spec, None).unwrap();
        refused(writer.picture(&[0; 16], 64 * 4));
        refused(writer.finish());
        let _ = std::fs::remove_dir_all(&root);
    }
}

/// A video written by GStreamer, on Linux, read back by its own decoders.
#[cfg(target_os = "linux")]
mod linux_encoders {
    use std::ffi::{CString, c_int, c_void};
    use std::path::{Path, PathBuf};
    use std::ptr::null_mut;

    use super::super::gst::gst;
    use super::super::{SoundSpec, VideoSpec, VideoWriter};
    use super::flat;
    use crate::error::AbyssError;

    type Ptr = *mut c_void;

    fn folder(name: &str) -> PathBuf {
        let root = std::env::temp_dir().join(format!("abyss-record-{name}"));
        let _ = std::fs::remove_dir_all(&root);
        std::fs::create_dir_all(&root).unwrap();
        root
    }

    /// A picture `width` by `height`: its top half `top`, its bottom half `bottom`.
    fn halves(width: u32, height: u32, top: [u8; 3], bottom: [u8; 3]) -> Vec<u8> {
        let mut picture = flat(width, height / 2, top);
        picture.extend(flat(width, height / 2, bottom));
        picture
    }

    fn near(got: [u8; 3], want: [u8; 3], within: u8) -> bool {
        got.iter().zip(want).all(|(got, want)| got.abs_diff(want) <= within)
    }

    /// `GstMapInfo`, as `gst/gstmemory.h` lays it out.
    #[repr(C)]
    struct MapInfo {
        memory: Ptr,
        flags: c_int,
        data: *mut u8,
        size: usize,
        maxsize: usize,
        user_data: [Ptr; 4],
        reserved: [Ptr; 4],
    }

    /// What a test reads a video back with besides what the writer calls: an app sink's samples
    /// and their buffers' bytes.
    struct Reading {
        try_pull: unsafe extern "C" fn(Ptr, u64) -> Ptr,
        is_eos: unsafe extern "C" fn(Ptr) -> c_int,
        sample_buffer: unsafe extern "C" fn(Ptr) -> Ptr,
        map: unsafe extern "C" fn(Ptr, *mut MapInfo, c_int) -> c_int,
        unmap: unsafe extern "C" fn(Ptr, *mut MapInfo),
        _libraries: [libloading::Library; 2],
    }

    fn reading() -> Reading {
        // SAFETY: GStreamer's libraries, each function looked up as its header declares it.
        unsafe {
            let core = libloading::Library::new("libgstreamer-1.0.so.0").unwrap();
            let app = libloading::Library::new("libgstapp-1.0.so.0").unwrap();
            Reading {
                try_pull: *app.get(b"gst_app_sink_try_pull_sample\0").unwrap(),
                is_eos: *app.get(b"gst_app_sink_is_eos\0").unwrap(),
                sample_buffer: *core.get(b"gst_sample_get_buffer\0").unwrap(),
                map: *core.get(b"gst_buffer_map\0").unwrap(),
                unmap: *core.get(b"gst_buffer_unmap\0").unwrap(),
                _libraries: [core, app],
            }
        }
    }

    /// What a video holds, read back by GStreamer's own decoders: each picture's time in
    /// nanoseconds and the color a quarter and three quarters down its middle, and how many frames
    /// of sound it has at 48 kHz and how loud they are, as the root of their mean square.
    struct Read {
        pictures: Vec<(u64, [u8; 3], [u8; 3])>,
        frames: u64,
        loudness: f64,
    }

    fn read_back(path: &Path, width: u32, height: u32, sound: bool) -> Read {
        let gst = gst().unwrap();
        let reading = reading();
        let mut text = format!(
            "filesrc name=file ! decodebin name=decode decode. ! video/x-raw ! queue ! \
             videoconvert ! video/x-raw,format=RGBA,width={width},height={height} ! appsink \
             name=pictures sync=false async=false"
        );
        if sound {
            text.push_str(
                " decode. ! audio/x-raw ! queue ! audioconvert ! audioresample ! \
                 audio/x-raw,format=F32LE,layout=interleaved,channels=2,rate=48000 ! appsink \
                 name=sound sync=false async=false",
            );
        }
        let text = CString::new(text).unwrap();
        let location = CString::new(path.to_str().unwrap()).unwrap();

        let mut read = Read { pictures: Vec::new(), frames: 0, loudness: 0.0 };
        let mut squares = 0.0;
        // SAFETY: test calls on what GStreamer made, each let go of once.
        unsafe {
            let mut error = null_mut();
            let pipeline = (gst.parse_launch)(text.as_ptr(), &mut error);
            assert!(error.is_null(), "{}", gst.taken(error));
            let file = (gst.bin_get_by_name)(pipeline, c"file".as_ptr());
            (gst.object_set)(file, c"location".as_ptr(), location.as_ptr(), null_mut::<i8>());
            (gst.object_unref)(file);
            let pictures = (gst.bin_get_by_name)(pipeline, c"pictures".as_ptr());
            let sounds = sound.then(|| (gst.bin_get_by_name)(pipeline, c"sound".as_ptr()));
            (gst.set_state)(pipeline, 4);

            let deadline = std::time::Instant::now() + std::time::Duration::from_secs(60);
            let (mut pictures_done, mut sound_done) = (false, !sound);
            while !(pictures_done && sound_done) {
                assert!(std::time::Instant::now() < deadline, "the video was not read in time");
                if let Some(why) = gst.error_of(pipeline, 0, false) {
                    panic!("the video could not be read: {why}");
                }

                if !pictures_done {
                    let sample = (reading.try_pull)(pictures, 10_000_000);
                    if sample.is_null() {
                        pictures_done = (reading.is_eos)(pictures) != 0;
                    } else {
                        let buffer = (reading.sample_buffer)(sample);
                        let time = buffer.cast::<u8>().add(72).cast::<u64>().read_unaligned();
                        let mut map = std::mem::zeroed::<MapInfo>();
                        assert_ne!((reading.map)(buffer, &mut map, 1), 0);
                        let bytes = std::slice::from_raw_parts(map.data, map.size);
                        let at = |row: u32| {
                            let start = ((row * width + width / 2) * 4) as usize;
                            [bytes[start], bytes[start + 1], bytes[start + 2]]
                        };
                        read.pictures.push((time, at(height / 4), at(height * 3 / 4)));
                        (reading.unmap)(buffer, &mut map);
                        (gst.mini_object_unref)(sample);
                    }
                }

                if let Some(sounds) = sounds.filter(|_| !sound_done) {
                    let sample = (reading.try_pull)(sounds, 10_000_000);
                    if sample.is_null() {
                        sound_done = (reading.is_eos)(sounds) != 0;
                    } else {
                        let buffer = (reading.sample_buffer)(sample);
                        let mut map = std::mem::zeroed::<MapInfo>();
                        assert_ne!((reading.map)(buffer, &mut map, 1), 0);
                        let bytes = std::slice::from_raw_parts(map.data, map.size);
                        for sample in bytes.as_chunks::<4>().0 {
                            let value = f64::from(f32::from_le_bytes(*sample));
                            squares += value * value;
                        }
                        read.frames += (map.size / 8) as u64;
                        (reading.unmap)(buffer, &mut map);
                        (gst.mini_object_unref)(sample);
                    }
                }
            }

            (gst.set_state)(pipeline, 1);
            (gst.object_unref)(pictures);
            if let Some(sounds) = sounds {
                (gst.object_unref)(sounds);
            }
            (gst.object_unref)(pipeline);
        }
        if read.frames > 0 {
            read.loudness = (squares / (read.frames * 2) as f64).sqrt();
        }
        read
    }

    /// A video is written where it was asked to be, or beside it as a WebM where it is one, and read
    /// back: each picture there, in order, a thirtieth of a second apart, the right way up and in
    /// the colors drawn.
    #[test]
    fn a_video_is_written_with_its_pictures_in_order_and_their_colors() {
        let root = folder("pictures");
        let path = root.join("pictures.mp4");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 2_000_000 };

        let mut writer = VideoWriter::create(&path, spec, None).unwrap();
        let written = writer.path().to_path_buf();
        assert!(written == path || written == root.join("pictures.webm"), "{}", written.display());
        for at in 0..30 {
            let picture = if at < 15 {
                halves(64, 48, [255, 0, 0], [0, 0, 255])
            } else {
                halves(64, 48, [0, 255, 0], [255, 255, 255])
            };
            writer.picture(&picture, 64 * 4).unwrap();
        }
        assert_eq!(writer.pictures(), 30);
        writer.finish().unwrap();
        assert!(written.is_file());

        let read = read_back(&written, 64, 48, false);
        assert_eq!(read.pictures.len(), 30);
        for (at, (time, top, bottom)) in read.pictures.iter().enumerate() {
            // A WebM keeps its times to the millisecond.
            let want = at as u64 * 1_000_000_000 / 30;
            assert!(time.abs_diff(want) <= 1_000_000, "picture {at} at {time}");
            let (want_top, want_bottom) =
                if at < 15 { ([255, 0, 0], [0, 0, 255]) } else { ([0, 255, 0], [255, 255, 255]) };
            assert!(near(*top, want_top, 24), "picture {at}'s top: {top:?}");
            assert!(near(*bottom, want_bottom, 24), "picture {at}'s bottom: {bottom:?}");
        }
        let _ = std::fs::remove_dir_all(&root);
    }

    /// A video's sound is kept beside its pictures: a second of a tone is a second of sound, as loud
    /// as it was given.
    #[test]
    fn a_videos_sound_is_kept_beside_its_pictures() {
        let root = folder("sound");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };

        let mut writer =
            VideoWriter::create(&root.join("sound.mp4"), spec, Some(SoundSpec { rate: 48_000 }))
                .unwrap();
        let written = writer.path().to_path_buf();
        let gray = flat(64, 48, [128, 128, 128]);
        for at in 0..30u32 {
            writer.picture(&gray, 64 * 4).unwrap();
            let tone: Vec<[f32; 2]> = (at * 1600..(at + 1) * 1600)
                .map(|frame| {
                    let value =
                        0.5 * (frame as f32 * 440.0 * core::f32::consts::TAU / 48_000.0).sin();
                    [value, value]
                })
                .collect();
            writer.sound(&tone).unwrap();
        }
        writer.finish().unwrap();

        let read = read_back(&written, 64, 48, true);
        assert_eq!(read.pictures.len(), 30);
        assert!(read.frames.abs_diff(48_000) <= 2_048, "{} frames of sound", read.frames);
        let want = 0.5 / core::f64::consts::SQRT_2;
        assert!((read.loudness - want).abs() < want * 0.2, "as loud as {}", read.loudness);
        let _ = std::fs::remove_dir_all(&root);
    }

    /// Pictures are taken where the sound stops coming, and sound where it comes all at once:
    /// neither waits for the other - three seconds of pictures after a thirtieth of a second of
    /// sound, and the three seconds of sound after them.
    #[test]
    fn pictures_and_sound_are_taken_however_far_apart_they_come() {
        let root = folder("apart");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };

        let mut writer =
            VideoWriter::create(&root.join("apart.mp4"), spec, Some(SoundSpec { rate: 48_000 }))
                .unwrap();
        let written = writer.path().to_path_buf();
        let gray = flat(64, 48, [128, 128, 128]);
        writer.sound(&[[0.25; 2]; 1_600]).unwrap();
        for _ in 0..90 {
            writer.picture(&gray, 64 * 4).unwrap();
        }
        writer.sound(&vec![[0.25; 2]; 144_000]).unwrap();
        writer.finish().unwrap();

        let read = read_back(&written, 64, 48, true);
        assert_eq!(read.pictures.len(), 90);
        assert!(read.frames.abs_diff(145_600) <= 2_048, "{} frames of sound", read.frames);
        let _ = std::fs::remove_dir_all(&root);
    }

    /// What cannot be written is refused, saying why: a spec it cannot be made at, a folder that
    /// is not there, a picture short of its bytes, and a video given no pictures.
    #[test]
    fn what_cannot_be_written_is_refused() {
        let root = folder("refused");
        let spec = VideoSpec { width: 64, height: 48, fps: 30, bitrate: 1_000_000 };
        let refused = |result: Result<(), AbyssError>| {
            assert!(matches!(result, Err(AbyssError::InvalidRecording(_))), "{result:?}");
        };

        refused(
            VideoWriter::create(&root.join("a.mp4"), VideoSpec { width: 63, ..spec }, None)
                .map(drop),
        );
        refused(
            VideoWriter::create(&root.join("b.mp4"), spec, Some(SoundSpec { rate: 8_000 }))
                .map(drop),
        );
        refused(VideoWriter::create(&root.join("none").join("c.mp4"), spec, None).map(drop));

        let mut writer = VideoWriter::create(&root.join("d.mp4"), spec, None).unwrap();
        refused(writer.picture(&[0; 16], 64 * 4));
        refused(writer.finish());
        let _ = std::fs::remove_dir_all(&root);
    }
}
