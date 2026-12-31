//! Every request from the pages arrives here. The shell answers the few that need a window or a
//! Windows-wide setting, and passes the rest to the engine. docs/CONTRACT.md lists which is which.

use std::{path::PathBuf, str::FromStr, sync::Mutex, sync::atomic::Ordering};

use serde_json::{Value, json};
use tauri::{AppHandle, Manager, State, WebviewWindow};
use tauri_plugin_autostart::ManagerExt as _;
use tauri_plugin_dialog::DialogExt as _;
use tauri_plugin_global_shortcut::{GlobalShortcutExt as _, Shortcut, ShortcutState};

use crate::{
    engine::{CallError, Engine},
    windows::{self, Windows},
};

pub const DEFAULT_HOTKEY: &str = "Ctrl+Shift+Space";

/// The quick search keys that are registered with Windows now.
#[derive(Default)]
pub struct Hotkey(Mutex<Option<Shortcut>>);

fn shell_error(error: impl std::fmt::Display) -> CallError {
    CallError::new("internal", error.to_string())
}

/// "Ctrl+Win+K" as Windows users write it. The library calls the Windows key "Super".
fn parse(keys: &str) -> Option<Shortcut> {
    Shortcut::from_str(&keys.replace("Win+", "Super+")).ok()
}

/// Registers new quick search keys and lets go of the old ones. Keeps the old ones on failure.
pub fn use_hotkey(app: &AppHandle, keys: &str) -> Result<(), CallError> {
    let shortcut = parse(keys).ok_or_else(|| shell_error("unknown keys"))?;
    let state = app.state::<Hotkey>();
    let mut current = state.0.lock().unwrap();
    if *current == Some(shortcut) {
        return Ok(());
    }
    app.global_shortcut()
        .on_shortcut(shortcut, |app, _, event| {
            if event.state == ShortcutState::Pressed {
                let _ = windows::toggle_quick(app);
            }
        })
        .map_err(|_| CallError::new("notSupported", format!("{keys} is already used by another app.")))?;
    if let Some(old) = current.replace(shortcut) {
        let _ = app.global_shortcut().unregister(old);
    }
    Ok(())
}

fn hotkey_available(app: &AppHandle, keys: &str) -> bool {
    let Some(shortcut) = parse(keys) else { return false };
    if *app.state::<Hotkey>().0.lock().unwrap() == Some(shortcut) {
        return true;
    }
    // The only way to know is to try.
    let free = app.global_shortcut().register(shortcut).is_ok();
    if free {
        let _ = app.global_shortcut().unregister(shortcut);
    }
    free
}

/// Makes Windows match the saved settings.
fn apply(app: &AppHandle, settings: &Value) {
    if let Some(keys) = settings["hotkey"].as_str() {
        let _ = use_hotkey(app, keys);
    }
    if let Some(on) = settings["startWithWindows"].as_bool() {
        let autostart = app.autolaunch();
        if autostart.is_enabled().ok() != Some(on) {
            let _ = if on { autostart.enable() } else { autostart.disable() };
        }
    }
}

async fn drag(app: &AppHandle, window: WebviewWindow, engine: &Engine, params: Value) -> Result<Value, CallError> {
    let paths = engine.call("shell.getPaths", params).await?;
    let paths: Vec<PathBuf> = serde_json::from_value(paths).map_err(shell_error)?;
    if paths.is_empty() {
        return Ok(Value::Null);
    }
    let handle = app.clone();
    app.run_on_main_thread(move || {
        let dragging = &handle.state::<Windows>().dragging;
        dragging.store(true, Ordering::Relaxed);
        #[cfg(target_os = "linux")]
        let Ok(window) = window.gtk_window() else { return };
        let done = handle.clone();
        let result = drag::start_drag(
            &window,
            drag::DragItem::Files(paths),
            drag::Image::Raw(include_bytes!("../icons/32x32.png").to_vec()),
            move |_, _| done.state::<Windows>().dragging.store(false, Ordering::Relaxed),
            drag::Options::default(),
        );
        if result.is_err() {
            dragging.store(false, Ordering::Relaxed);
        }
    })
    .map_err(shell_error)?;
    Ok(Value::Null)
}

#[tauri::command]
pub async fn call(app: AppHandle, window: WebviewWindow, engine: State<'_, Engine>, method: String, params: Value) -> Result<Value, CallError> {
    match method.as_str() {
        "folders.pick" => {
            let picked = app.dialog().file().set_parent(&window).blocking_pick_folder();
            Ok(json!(picked.map(|p| p.to_string())))
        }
        "hotkey.check" => Ok(json!({ "available": hotkey_available(&app, params["hotkey"].as_str().unwrap_or_default()) })),
        "window.showMain" => windows::show_main(&app, Some(params)).map(|()| Value::Null).map_err(shell_error),
        "window.hideQuick" => windows::hide_quick(&app).map(|()| Value::Null).map_err(shell_error),
        "items.drag" => drag(&app, window, &engine, params).await,
        "app.getState" => {
            // Also the "Try again" button, so a stopped engine gets another chance.
            engine.start();
            let state = engine.call(&method, params).await?;
            apply(&app, &state["settings"]);
            Ok(state)
        }
        "settings.update" => {
            let settings = engine.call(&method, params).await?;
            apply(&app, &settings);
            Ok(settings)
        }
        "items.open" | "items.reveal" | "app.openStore" | "app.openLink" => {
            // Lets the app that opens come to the front, which Windows otherwise blocks.
            #[cfg(windows)]
            unsafe {
                use windows_sys::Win32::UI::WindowsAndMessaging::{ASFW_ANY, AllowSetForegroundWindow};
                AllowSetForegroundWindow(ASFW_ANY);
            }
            engine.call(&method, params).await
        }
        _ => engine.call(&method, params).await,
    }
}

/// The main window asks for this once it listens, in case it was opened to show something.
#[tauri::command]
pub fn take_pending(windows: State<'_, Windows>) -> Option<Value> {
    windows.pending.lock().unwrap().take()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn understands_the_keys_the_page_sends() {
        for keys in [DEFAULT_HOTKEY, "Ctrl+Alt+K", "Alt+1", "Ctrl+Alt+Shift+Win+F12", "Win+Shift+Z"] {
            assert!(parse(keys).is_some(), "{keys}");
        }
    }
}
