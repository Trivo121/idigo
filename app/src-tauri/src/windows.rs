//! The two windows. The main one is closed for real to give its memory back, and made again when
//! needed. The quick search one is made once and kept hidden, so it opens at once.

use std::sync::{
    Mutex,
    atomic::{AtomicBool, Ordering},
};

use serde_json::{Value, json};
use tauri::{AppHandle, Emitter, Manager, PhysicalPosition, Runtime, WebviewUrl, WebviewWindow, WebviewWindowBuilder, WindowEvent, webview::PageLoadEvent};

const QUICK_WIDTH: f64 = 680.0;
const QUICK_HEIGHT: f64 = 460.0;

#[derive(Default)]
pub struct Windows {
    /// What the main window should show, kept until its page is ready to ask for it.
    pub pending: Mutex<Option<Value>>,
    /// The quick window must stay while a picture is being dragged out of it.
    pub dragging: AtomicBool,
}

pub fn show_main<R: Runtime>(app: &AppHandle<R>, target: Option<Value>) -> tauri::Result<()> {
    if let Some(window) = app.get_webview_window("main") {
        window.unminimize()?;
        window.show()?;
        window.set_focus()?;
        if let Some(target) = target {
            window.emit("main:show", target)?;
        }
        return Ok(());
    }
    *app.state::<Windows>().pending.lock().unwrap() = target;
    WebviewWindowBuilder::new(app, "main", WebviewUrl::default())
        .title(app.package_info().name.clone())
        .inner_size(1180.0, 760.0)
        .min_inner_size(560.0, 400.0)
        .center()
        .visible(false)
        // Shown once there is something to see, so there is no white flash.
        .on_page_load(|window, load| {
            if load.event() == PageLoadEvent::Finished {
                let _ = window.show().and_then(|()| window.set_focus());
            }
        })
        .build()?;
    Ok(())
}

pub fn create_quick<R: Runtime>(app: &AppHandle<R>) -> tauri::Result<WebviewWindow<R>> {
    let window = WebviewWindowBuilder::new(app, "quick", WebviewUrl::App("index.html?window=quick".into()))
        .title("Quick search")
        .inner_size(QUICK_WIDTH, QUICK_HEIGHT)
        .resizable(false)
        .decorations(false)
        .always_on_top(true)
        .skip_taskbar(true)
        .visible(false)
        .build()?;
    let quick = window.clone();
    window.on_window_event(move |event| match event {
        WindowEvent::Focused(false) if !quick.state::<Windows>().dragging.load(Ordering::Relaxed) => {
            let _ = quick.hide();
        }
        // Alt+F4 hides it, like Esc.
        WindowEvent::CloseRequested { api, .. } => {
            api.prevent_close();
            let _ = quick.hide();
        }
        _ => {}
    });
    Ok(window)
}

/// Opens quick search on the screen the mouse is on, or hides it if it is already open.
pub fn toggle_quick<R: Runtime>(app: &AppHandle<R>) -> tauri::Result<()> {
    let window = match app.get_webview_window("quick") {
        Some(window) => window,
        None => create_quick(app)?,
    };
    if window.is_visible()? && window.is_focused()? {
        return window.hide();
    }
    let cursor = app.cursor_position()?;
    if let Some(screen) = app.monitor_from_point(cursor.x, cursor.y)? {
        let area = screen.work_area();
        let width = QUICK_WIDTH * screen.scale_factor();
        let x = f64::from(area.position.x) + (f64::from(area.size.width) - width) / 2.0;
        let y = f64::from(area.position.y) + f64::from(area.size.height) * 0.18;
        window.set_position(PhysicalPosition::new(x, y))?;
    }
    window.show()?;
    window.set_focus()?;
    window.emit("quick:shown", json!({}))
}

pub fn hide_quick<R: Runtime>(app: &AppHandle<R>) -> tauri::Result<()> {
    app.get_webview_window("quick").map_or(Ok(()), |w| w.hide())
}
