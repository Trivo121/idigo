// No console window behind the app.
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod commands;
mod engine;
mod files;
#[cfg(windows)]
mod job;
mod windows;

use std::{env, path::PathBuf};

use engine::Engine;
use serde_json::json;
use tauri::{
    AppHandle, Emitter, Manager, RunEvent,
    menu::{Menu, MenuItem},
    tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent},
};
use tauri_plugin_window_state::StateFlags;

/// Passed when Windows starts the app at sign-in: the tray icon and quick search, but no window.
const BACKGROUND: &str = "--background";

/// In the folder "engine" next to the app when installed. IDIGO_ENGINE points elsewhere while developing.
fn engine_program() -> PathBuf {
    env::var_os("IDIGO_ENGINE").map(PathBuf::from).unwrap_or_else(|| {
        let folder = env::current_exe().ok().and_then(|p| p.parent().map(PathBuf::from)).unwrap_or_default();
        folder.join("engine").join(format!("idigo-engine{}", env::consts::EXE_SUFFIX))
    })
}

fn add_tray(app: &AppHandle) -> tauri::Result<()> {
    let name = app.package_info().name.clone();
    let menu = Menu::with_items(
        app,
        &[
            &MenuItem::with_id(app, "open", format!("Open {name}"), true, None::<&str>)?,
            &MenuItem::with_id(app, "quick", "Quick search", true, None::<&str>)?,
            &MenuItem::with_id(app, "quit", "Quit", true, None::<&str>)?,
        ],
    )?;
    TrayIconBuilder::new()
        .icon(app.default_window_icon().expect("the app has an icon").clone())
        .tooltip(name)
        .menu(&menu)
        .show_menu_on_left_click(false)
        .on_menu_event(|app, event| {
            let _ = match event.id.as_ref() {
                "open" => windows::show_main(app, None),
                "quick" => windows::toggle_quick(app),
                _ => {
                    app.exit(0);
                    Ok(())
                }
            };
        })
        .on_tray_icon_event(|tray, event| {
            if let TrayIconEvent::Click { button: MouseButton::Left, button_state: MouseButtonState::Up, .. } = event {
                let _ = windows::show_main(tray.app_handle(), None);
            }
        })
        .build(app)?;
    Ok(())
}

fn main() {
    tauri::Builder::default()
        // Must come first: a second start only brings this one forward.
        .plugin(tauri_plugin_single_instance::init(|app, _, _| {
            let _ = windows::show_main(app, None);
        }))
        .plugin(
            tauri_plugin_window_state::Builder::default()
                .with_denylist(&["quick"])
                .with_state_flags(StateFlags::SIZE | StateFlags::POSITION | StateFlags::MAXIMIZED)
                .build(),
        )
        .plugin(tauri_plugin_autostart::Builder::new().arg(BACKGROUND).build())
        .plugin(tauri_plugin_dialog::init())
        .plugin(tauri_plugin_global_shortcut::Builder::new().build())
        .manage(windows::Windows::default())
        .manage(commands::Hotkey::default())
        .invoke_handler(tauri::generate_handler![commands::call, commands::take_pending])
        .register_asynchronous_uri_scheme_protocol("thumb", |context, request, responder| {
            let app = context.app_handle().clone();
            tauri::async_runtime::spawn_blocking(move || {
                let path = files::id_of(&request).zip(data_folder(&app).ok()).map(|(id, data)| (files::thumb_path(&data, id), "image/webp".into()));
                responder.respond(files::serve(path, &request));
            });
        })
        .register_asynchronous_uri_scheme_protocol("media", |context, request, responder| {
            let engine = context.app_handle().state::<Engine>().inner().clone();
            tauri::async_runtime::spawn(async move {
                let mut path = None;
                if let Some(id) = files::id_of(&request) {
                    let media = engine.call("shell.getMedia", json!({ "id": id })).await.unwrap_or_default();
                    path = media["path"].as_str().zip(media["mime"].as_str()).map(|(p, m)| (PathBuf::from(p), m.to_owned()));
                }
                tauri::async_runtime::spawn_blocking(move || responder.respond(files::serve(path, &request)));
            });
        })
        .setup(|app| {
            let app = app.handle();
            let data = data_folder(app)?;
            std::fs::create_dir_all(&data)?;
            let events = app.clone();
            let engine = Engine::new(engine_program(), vec!["--data".into(), data.to_string_lossy().into_owned()], move |name, payload| {
                // Tauri event names cannot contain dots.
                let _ = events.emit(&name.replace('.', ":"), payload);
            });
            engine.start();
            app.manage(engine);
            add_tray(app)?;
            // Works at once. The saved keys replace these as soon as the engine answers.
            let _ = commands::use_hotkey(app, commands::DEFAULT_HOTKEY);
            if !env::args().any(|a| a == BACKGROUND) {
                windows::show_main(app, None)?;
            }
            windows::create_quick(app)?;
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("the app could not start")
        .run(|app, event| match event {
            // Closing the last window keeps the tray icon and quick search. Quit has an exit code.
            RunEvent::ExitRequested { code: None, api, .. } => api.prevent_exit(),
            RunEvent::Exit => app.state::<Engine>().quit(),
            _ => {}
        });
}

/// %LOCALAPPDATA%\Idigo on Windows. The engine is told to use the same folder.
fn data_folder(app: &AppHandle) -> tauri::Result<PathBuf> {
    Ok(app.path().local_data_dir()?.join(&app.package_info().name))
}
