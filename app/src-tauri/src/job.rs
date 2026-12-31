//! Makes Windows end the engine when this app ends for any reason, a crash included.

use std::{mem::size_of, os::windows::io::AsRawHandle, process::Child, ptr::null, sync::OnceLock};

use windows_sys::Win32::System::JobObjects::{
    AssignProcessToJobObject, CreateJobObjectW, JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE, JOBOBJECT_EXTENDED_LIMIT_INFORMATION,
    JobObjectExtendedLimitInformation, SetInformationJobObject,
};

/// The job is never closed by hand. Windows closes it with this process, which ends the engine.
static JOB: OnceLock<isize> = OnceLock::new();

pub fn end_with_this_process(child: &Child) {
    let job = *JOB.get_or_init(|| unsafe {
        let job = CreateJobObjectW(null(), null());
        let mut limits: JOBOBJECT_EXTENDED_LIMIT_INFORMATION = std::mem::zeroed();
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        SetInformationJobObject(
            job,
            JobObjectExtendedLimitInformation,
            (&raw const limits).cast(),
            size_of::<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>() as u32,
        );
        job as isize
    });
    unsafe { AssignProcessToJobObject(job as _, child.as_raw_handle() as _) };
}
