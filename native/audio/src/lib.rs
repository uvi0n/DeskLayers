use std::path::Path;
use windows::core::{Interface, GUID, PWSTR, Result};
use windows::Win32::Foundation::{CloseHandle, ERROR_SUCCESS, HANDLE};
use windows::Win32::Media::Audio::*;
use windows::Win32::Storage::Packaging::Appx::GetApplicationUserModelId;
use windows::Win32::System::Com::{CoCreateInstance, CLSCTX_ALL};
use windows::Win32::System::Threading::{OpenProcess, QueryFullProcessImageNameW, PROCESS_NAME_WIN32, PROCESS_QUERY_LIMITED_INFORMATION};

struct Process(HANDLE);
impl Drop for Process {
    fn drop(&mut self) { unsafe { let _ = CloseHandle(self.0); } }
}

fn matches(pid: u32, source: &str) -> bool {
    unsafe {
        let Ok(handle) = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid) else { return false; };
        let process = Process(handle);
        let mut id = [0u16; 256];
        let mut len = id.len() as u32;
        if GetApplicationUserModelId(process.0, &mut len, PWSTR(id.as_mut_ptr())) == ERROR_SUCCESS {
            let end = id.iter().position(|&c| c == 0).unwrap_or(id.len());
            if String::from_utf16_lossy(&id[..end]).eq_ignore_ascii_case(source) { return true; }
        }
        let mut image = vec![0u16; 32768];
        let mut len = image.len() as u32;
        if QueryFullProcessImageNameW(process.0, PROCESS_NAME_WIN32, PWSTR(image.as_mut_ptr()), &mut len).is_err() { return false; }
        let name = String::from_utf16_lossy(&image[..len as usize]);
        let path = Path::new(&name);
        let filename = Path::new(source).file_name().and_then(|s| s.to_str());
        path.file_name().and_then(|s| s.to_str()).zip(filename).is_some_and(|(a,b)| a.eq_ignore_ascii_case(b))
            || path.file_stem().and_then(|s| s.to_str()).is_some_and(|s| s.eq_ignore_ascii_case(source))
    }
}

unsafe fn adjust_session(session: IAudioSessionControl, source: &str, delta: f32) -> Result<Option<i32>> {
    let control: IAudioSessionControl2 = session.cast()?;
    if control.GetState()? == AudioSessionStateExpired || !matches(control.GetProcessId()?, source) { return Ok(None); }
    let volume: ISimpleAudioVolume = control.cast()?;
    let value = (volume.GetMasterVolume()? + delta).clamp(0.0, 1.0);
    if delta != 0.0 { volume.SetMasterVolume(value, &GUID::zeroed())?; }
    Ok(Some((value * 100.0).round() as i32))
}

unsafe fn adjust(source: &str, delta: f32) -> Result<i32> {
    let enumerator: IMMDeviceEnumerator = CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL)?;
    let devices = enumerator.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE)?;
    let mut level = -1;
    for i in 0..devices.GetCount()? {
        let Ok(device) = devices.Item(i) else { continue; };
        let Ok(manager) = device.Activate::<IAudioSessionManager2>(CLSCTX_ALL, None) else { continue; };
        let Ok(sessions) = manager.GetSessionEnumerator() else { continue; };
        for j in 0..sessions.GetCount().unwrap_or(0) {
            if let Ok(session) = sessions.GetSession(j) {
                if let Ok(Some(value)) = adjust_session(session, source, delta) { level = value; }
            }
        }
    }
    Ok(level)
}

/// Caller supplies a valid UTF-16 buffer on a COM-initialized thread.
/// Returns volume percent, or -1 if no matching audio session was available.
#[no_mangle]
pub unsafe extern "system" fn player_volume(source: *const u16, length: u32, delta: f32) -> i32 {
    if source.is_null() || length == 0 || length > 32768 || !delta.is_finite() { return -1; }
    let Ok(name) = String::from_utf16(std::slice::from_raw_parts(source, length as usize)) else { return -1; };
    adjust(&name, delta).unwrap_or(-1)
}
