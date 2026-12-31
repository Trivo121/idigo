//! Serves thumbnails and full pictures to the pages, as http://thumb.localhost/<id> and
//! http://media.localhost/<id>. A page can only name an item id, never a file path.

use std::{
    fs::File,
    io::{self, Read, Seek, SeekFrom},
    path::{Path, PathBuf},
};

use tauri::http::{Request, Response, StatusCode, header};

/// Videos are sent in pieces of this size, so a large file never fills the memory.
const PIECE: u64 = 4 * 1024 * 1024;

pub fn id_of(request: &Request<Vec<u8>>) -> Option<u64> {
    request.uri().path().trim_start_matches('/').parse().ok()
}

/// The engine writes thumbnails here. A thousand per folder keeps Windows folders fast.
pub fn thumb_path(data: &Path, id: u64) -> PathBuf {
    data.join("thumbs").join((id / 1000).to_string()).join(format!("{id}.webp"))
}

/// Reads "bytes=5-" or "bytes=5-99". Anything else counts as no range.
fn range_of(header: Option<&str>, size: u64) -> Option<(u64, u64)> {
    let (from, to) = header?.strip_prefix("bytes=")?.split_once('-')?;
    let from: u64 = from.parse().ok()?;
    let to = to.parse().unwrap_or(u64::MAX).min(size.checked_sub(1)?).min(from.saturating_add(PIECE - 1));
    (from <= to).then_some((from, to))
}

fn respond(path: &Path, mime: &str, range: Option<&str>) -> io::Result<Response<Vec<u8>>> {
    let mut file = File::open(path)?;
    let size = file.metadata()?.len();
    // The version in the address changes with the file, so a copy can be kept forever.
    let response = Response::builder()
        .header(header::CONTENT_TYPE, mime)
        .header(header::CACHE_CONTROL, "private, max-age=31536000, immutable")
        .header(header::ACCEPT_RANGES, "bytes")
        .header(header::X_CONTENT_TYPE_OPTIONS, "nosniff");
    let mut body = Vec::new();
    let response = if let Some((from, to)) = range_of(range, size) {
        file.seek(SeekFrom::Start(from))?;
        file.take(to - from + 1).read_to_end(&mut body)?;
        response.status(StatusCode::PARTIAL_CONTENT).header(header::CONTENT_RANGE, format!("bytes {from}-{to}/{size}"))
    } else {
        file.read_to_end(&mut body)?;
        response
    };
    response.body(body).map_err(io::Error::other)
}

pub fn serve(path: Option<(PathBuf, String)>, request: &Request<Vec<u8>>) -> Response<Vec<u8>> {
    let range = request.headers().get(header::RANGE).and_then(|r| r.to_str().ok());
    path.and_then(|(path, mime)| respond(&path, &mime, range).ok()).unwrap_or_else(|| {
        Response::builder().status(StatusCode::NOT_FOUND).body(Vec::new()).expect("a fixed answer is valid")
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn only_numbers_are_ids() {
        let id = |uri: &str| id_of(&Request::builder().uri(uri).body(Vec::new()).unwrap());
        assert_eq!(id("http://thumb.localhost/42?v=3"), Some(42));
        assert_eq!(id("thumb://localhost/42"), Some(42));
        assert_eq!(id("http://thumb.localhost/../../secret"), None);
        assert_eq!(id("http://thumb.localhost/C:/Users"), None);
        assert_eq!(id("http://thumb.localhost/"), None);
        assert_eq!(thumb_path(Path::new("d"), 12_345), Path::new("d/thumbs/12/12345.webp"));
    }

    #[test]
    fn reads_ranges() {
        assert_eq!(range_of(Some("bytes=0-"), 100), Some((0, 99)));
        assert_eq!(range_of(Some("bytes=10-19"), 100), Some((10, 19)));
        assert_eq!(range_of(Some("bytes=0-"), PIECE * 3), Some((0, PIECE - 1)));
        assert_eq!(range_of(Some("bytes=100-"), 100), None);
        assert_eq!(range_of(Some("bytes=0-"), 0), None);
        assert_eq!(range_of(Some("bytes=-5"), 100), None);
        assert_eq!(range_of(None, 100), None);
    }

    #[test]
    fn serves_whole_files_pieces_and_nothing() {
        let path = std::env::temp_dir().join(format!("idigo-test-{}", std::process::id()));
        std::fs::write(&path, b"0123456789").unwrap();
        let get = |range: Option<&str>, path: PathBuf| {
            let mut request = Request::builder().uri("http://media.localhost/1");
            if let Some(range) = range {
                request = request.header(header::RANGE, range);
            }
            serve(Some((path, "video/mp4".into())), &request.body(Vec::new()).unwrap())
        };
        let whole = get(None, path.clone());
        assert_eq!((whole.status(), whole.body().as_slice()), (StatusCode::OK, b"0123456789".as_slice()));
        let part = get(Some("bytes=2-4"), path.clone());
        assert_eq!((part.status(), part.body().as_slice()), (StatusCode::PARTIAL_CONTENT, b"234".as_slice()));
        assert_eq!(part.headers()[header::CONTENT_RANGE], "bytes 2-4/10");
        std::fs::remove_file(&path).unwrap();
        assert_eq!(get(None, path).status(), StatusCode::NOT_FOUND);
    }
}
