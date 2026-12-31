//! Runs the C# engine and talks to it: one JSON message per line, over standard input and output.
//! This file knows nothing about Tauri, so it can be tested alone. See docs/CONTRACT.md.

use std::{
    collections::HashMap,
    io::{BufRead, BufReader, Write},
    path::PathBuf,
    process::{Child, ChildStdin, Command, Stdio},
    sync::{
        Arc, Mutex,
        atomic::{AtomicU64, Ordering},
    },
    thread,
    time::{Duration, Instant},
};

use serde::Serialize;
use serde_json::{Value, json};
use tokio::sync::{oneshot, watch};

/// After this many crashes within `CRASH_WINDOW` the engine stays stopped until the user tries again.
const MAX_CRASHES: usize = 3;
const CRASH_WINDOW: Duration = Duration::from_secs(300);
const RESTART_PAUSE: Duration = Duration::from_millis(500);
const START_WAIT: Duration = Duration::from_secs(10);
const QUIT_WAIT: Duration = Duration::from_secs(4);

#[derive(Debug, Clone, Serialize, PartialEq)]
pub struct CallError {
    pub code: String,
    pub message: String,
}

impl CallError {
    pub fn new(code: &str, message: impl Into<String>) -> Self {
        Self { code: code.into(), message: message.into() }
    }
    fn stopped() -> Self {
        Self::new("engineStopped", "The search engine stopped. Try again.")
    }
}

type Reply = Result<Value, CallError>;
type EventHandler = Box<dyn Fn(&str, Value) + Send + Sync>;

#[derive(Clone, Copy, PartialEq)]
enum Phase {
    Stopped,
    Starting,
    Running,
}

struct Process {
    child: Child,
    input: Option<ChildStdin>,
}

struct Inner {
    program: PathBuf,
    args: Vec<String>,
    on_event: EventHandler,
    phase: watch::Sender<Phase>,
    process: Mutex<Option<Process>>,
    waiting: Mutex<HashMap<u64, oneshot::Sender<Reply>>>,
    next_id: AtomicU64,
    crashes: Mutex<Vec<Instant>>,
    quitting: watch::Sender<bool>,
}

#[derive(Clone)]
pub struct Engine(Arc<Inner>);

impl Engine {
    /// `on_event` gets every message the engine sends by itself, and `engine.changed` when it
    /// came back after a crash or could not be brought back.
    pub fn new(program: PathBuf, args: Vec<String>, on_event: impl Fn(&str, Value) + Send + Sync + 'static) -> Self {
        Self(Arc::new(Inner {
            program,
            args,
            on_event: Box::new(on_event),
            phase: watch::Sender::new(Phase::Stopped),
            process: Mutex::new(None),
            waiting: Mutex::default(),
            next_id: AtomicU64::new(1),
            crashes: Mutex::default(),
            quitting: watch::Sender::new(false),
        }))
    }

    /// Starts the engine if it is not running. Forgets earlier crashes, since the user asked.
    pub fn start(&self) {
        let start = self.0.phase.send_if_modified(|p| {
            let stopped = *p == Phase::Stopped;
            if stopped {
                *p = Phase::Starting;
            }
            stopped
        });
        if start {
            self.0.crashes.lock().unwrap().clear();
            self.launch();
        }
    }

    fn launch(&self) {
        let mut command = Command::new(&self.0.program);
        command.args(&self.0.args).stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::null());
        #[cfg(windows)]
        {
            use std::os::windows::process::CommandExt;
            command.creation_flags(windows_sys::Win32::System::Threading::CREATE_NO_WINDOW);
        }
        let mut child = match command.spawn() {
            Ok(child) => child,
            // Trying again would not help: the file is missing or blocked.
            Err(_) => return self.give_up(),
        };
        #[cfg(windows)]
        crate::job::end_with_this_process(&child);
        let output = child.stdout.take().expect("output was piped");
        let input = child.stdin.take();
        *self.0.process.lock().unwrap() = Some(Process { child, input });
        self.0.phase.send_replace(Phase::Running);

        let engine = self.clone();
        thread::spawn(move || {
            for line in BufReader::new(output).lines() {
                let Ok(line) = line else { break };
                engine.receive(&line);
            }
            engine.ended();
        });
    }

    fn receive(&self, line: &str) {
        let Ok(mut message) = serde_json::from_str::<Value>(line) else { return };
        if let Some(method) = message["method"].as_str().map(str::to_owned) {
            return (self.0.on_event)(&method, message["params"].take());
        }
        let Some(id) = message["id"].as_u64() else { return };
        let Some(reply) = self.0.waiting.lock().unwrap().remove(&id) else { return };
        let _ = reply.send(match message.get("error") {
            Some(error) => Err(CallError::new(
                error["data"]["code"].as_str().unwrap_or("internal"),
                error["message"].as_str().unwrap_or("Something went wrong."),
            )),
            None => Ok(message["result"].take()),
        });
    }

    /// The output closed: the engine quit or crashed.
    fn ended(&self) {
        let process = self.0.process.lock().unwrap().take();
        if let Some(mut process) = process {
            // It cannot answer any more, so it must not stay behind either.
            let _ = process.child.kill();
            let _ = process.child.wait();
        }
        if *self.0.quitting.borrow() {
            self.0.phase.send_replace(Phase::Stopped);
            return self.fail_waiting();
        }
        self.0.phase.send_replace(Phase::Starting);
        self.fail_waiting();

        let too_many = {
            let mut crashes = self.0.crashes.lock().unwrap();
            crashes.retain(|at| at.elapsed() < CRASH_WINDOW);
            crashes.push(Instant::now());
            crashes.len() > MAX_CRASHES
        };
        if too_many {
            return self.give_up();
        }
        thread::sleep(RESTART_PAUSE);
        self.launch();
        if *self.0.phase.borrow() == Phase::Running {
            (self.0.on_event)("engine.changed", json!({ "running": true }));
        }
    }

    fn give_up(&self) {
        self.0.phase.send_replace(Phase::Stopped);
        self.fail_waiting();
        (self.0.on_event)("engine.changed", json!({ "running": false }));
    }

    fn fail_waiting(&self) {
        for (_, reply) in self.0.waiting.lock().unwrap().drain() {
            let _ = reply.send(Err(CallError::stopped()));
        }
    }

    pub async fn call(&self, method: &str, params: Value) -> Reply {
        // A restart takes a moment. Waiting for it is better than showing an error.
        let mut phase = self.0.phase.subscribe();
        let settled = tokio::time::timeout(START_WAIT, phase.wait_for(|p| *p != Phase::Starting)).await.is_ok();
        if !settled || *self.0.phase.borrow() != Phase::Running {
            return Err(CallError::stopped());
        }

        let id = self.0.next_id.fetch_add(1, Ordering::Relaxed);
        let (send, receive) = oneshot::channel();
        self.0.waiting.lock().unwrap().insert(id, send);
        let mut line = json!({ "jsonrpc": "2.0", "id": id, "method": method, "params": params }).to_string();
        line.push('\n');
        let sent = match self.0.process.lock().unwrap().as_mut().and_then(|p| p.input.as_mut()) {
            Some(input) => input.write_all(line.as_bytes()).and_then(|()| input.flush()).is_ok(),
            None => false,
        };
        if !sent {
            self.0.waiting.lock().unwrap().remove(&id);
            return Err(CallError::stopped());
        }
        receive.await.unwrap_or_else(|_| Err(CallError::stopped()))
    }

    /// Closes the engine's input, which asks it to finish what it is writing and quit.
    /// Ends it by force if that takes too long.
    pub fn quit(&self) {
        self.0.quitting.send_replace(true);
        if let Some(process) = self.0.process.lock().unwrap().as_mut() {
            process.input = None;
        }
        let deadline = Instant::now() + QUIT_WAIT;
        while Instant::now() < deadline {
            if self.0.process.lock().unwrap().is_none() {
                return;
            }
            thread::sleep(Duration::from_millis(20));
        }
        if let Some(process) = self.0.process.lock().unwrap().as_mut() {
            let _ = process.child.kill();
        }
    }
}

#[cfg(all(test, unix))]
mod tests {
    use super::*;
    use std::sync::mpsc;

    /// A tiny engine written in Python. It echoes, fails, crashes or sends an event on request.
    const FAKE: &str = r#"
import sys, json
print("not json", flush=True)
for line in sys.stdin:
    m = json.loads(line); id = m["id"]; method = m["method"]
    if method == "crash": sys.exit(1)
    if method == "event": print(json.dumps({"method": "library.changed", "params": {"reason": "added"}}), flush=True)
    if method == "fail": print(json.dumps({"id": id, "error": {"code": -32000, "message": "Taken.", "data": {"code": "nameTaken"}}}), flush=True)
    else: print(json.dumps({"id": id, "result": m["params"]}), flush=True)
"#;

    fn engine(program: &str) -> (Engine, mpsc::Receiver<(String, Value)>) {
        let (send, events) = mpsc::channel();
        let send = Mutex::new(send);
        let engine = Engine::new(program.into(), vec!["-c".into(), FAKE.into()], move |name, value| {
            let _ = send.lock().unwrap().send((name.into(), value));
        });
        (engine, events)
    }

    fn run<T>(work: impl Future<Output = T>) -> T {
        tauri::async_runtime::block_on(work)
    }

    #[test]
    fn answers_requests_errors_and_events() {
        let (engine, events) = engine("python3");
        engine.start();
        run(async {
            let (a, b) = tokio::join!(engine.call("echo", json!({"n": 1})), engine.call("echo", json!({"n": 2})));
            assert_eq!((a.unwrap(), b.unwrap()), (json!({"n": 1}), json!({"n": 2})));
            assert_eq!(engine.call("fail", json!({})).await, Err(CallError::new("nameTaken", "Taken.")));
            engine.call("event", json!({})).await.unwrap();
        });
        assert_eq!(events.recv_timeout(Duration::from_secs(5)).unwrap(), ("library.changed".into(), json!({"reason": "added"})));
        engine.quit();
        assert!(run(engine.call("echo", json!({}))).is_err());
    }

    #[test]
    fn restarts_after_a_crash_then_gives_up_until_asked() {
        let (engine, events) = engine("python3");
        engine.start();
        for _ in 0..MAX_CRASHES {
            assert_eq!(run(engine.call("crash", json!({}))).unwrap_err().code, "engineStopped");
            // This waits for the restart instead of failing.
            assert_eq!(run(engine.call("echo", json!({"ok": 1}))).unwrap(), json!({"ok": 1}));
            assert_eq!(events.recv_timeout(Duration::from_secs(5)).unwrap(), ("engine.changed".into(), json!({"running": true})));
        }
        assert!(run(engine.call("crash", json!({}))).is_err());
        assert_eq!(events.recv_timeout(Duration::from_secs(5)).unwrap(), ("engine.changed".into(), json!({"running": false})));
        assert_eq!(run(engine.call("echo", json!({}))).unwrap_err().code, "engineStopped");
        engine.start();
        assert_eq!(run(engine.call("echo", json!({"ok": 2}))).unwrap(), json!({"ok": 2}));
        engine.quit();
    }

    #[test]
    fn says_so_when_the_engine_is_missing() {
        let (engine, events) = engine("/no/such/engine");
        engine.start();
        assert_eq!(events.recv_timeout(Duration::from_secs(5)).unwrap(), ("engine.changed".into(), json!({"running": false})));
        assert_eq!(run(engine.call("echo", json!({}))).unwrap_err().code, "engineStopped");
    }
}
