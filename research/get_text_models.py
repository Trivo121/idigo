"""
Fetches the models that read text in pictures (PP-OCRv6 by PaddlePaddle, Apache-2.0) into
research/models/text. Building the engine copies them next to idigo-engine.exe, and the installer
ships them.

    python research/get_text_models.py

Needs no extra packages. Files that are already there and correct are not fetched again.
"""
import hashlib
import json
import urllib.request
from pathlib import Path

# Name here: (repository, exact version, SHA-256 of the model). "careful" is the larger pair for difficult pages.
MODELS = {
    "find": ("PP-OCRv6_tiny_det_onnx", "2ba1506c0380b8f0b03dd142459aac66d4421f6c", "193bab7a04fca699a6c82e6abb5b81bdb28177f0abd4062552b04908dafb19f8"),
    "read": ("PP-OCRv6_tiny_rec_onnx", "2612ab37152ae0a677521bae4e1e3d4fb4cf7c30", "9ef676d6ed3c88256a2d92c640c44f25b0c40947e111b14b8be8f594091563e6"),
    "find-careful": ("PP-OCRv6_small_det_onnx", "28fe5895c24fd108c19eb3e8479f4ab385fbfc62", "d73e0058b7a8086bbd57f3d10b8bcd4ff95363f67e06e2762b5e814fe9c9410e"),
    "read-careful": ("PP-OCRv6_small_rec_onnx", "b8f84f0b80c529de40b4fbb3544b84fa7233a513", "5435fd747c9e0efe15a96d0b378d5bd157e9492ed8fd80edf08f30d02fa24634"),
}


def fetch(repository: str, version: str, file: str) -> bytes:
    with urllib.request.urlopen(f"https://huggingface.co/PaddlePaddle/{repository}/resolve/{version}/{file}") as answer:
        return answer.read()


def letters(settings: str) -> list[str]:
    """The list of letters a reading model knows, in the order of its answers."""
    result = []
    for line in settings.split("character_dict:\n")[1].split("\n"):
        # Only plain spaces are taken off, because a wide space is one of the letters.
        line = line.strip(" ")
        if not line.startswith("- "):
            break
        letter = line[2:]
        if letter[0] == "'" and len(letter) > 1:
            letter = letter[1:-1].replace("''", "'")
        elif letter[0] == '"' and len(letter) > 1:
            letter = json.loads(letter)
        result.append(letter)
    return result


def main() -> None:
    folder = Path(__file__).parent / "models" / "text"
    folder.mkdir(parents=True, exist_ok=True)
    for name, (repository, version, sha256) in MODELS.items():
        path = folder / f"{name}.onnx"
        if path.exists() and hashlib.sha256(path.read_bytes()).hexdigest() == sha256:
            print(f"{name}: already here")
            continue
        data = fetch(repository, version, "inference.onnx")
        if (found := hashlib.sha256(data).hexdigest()) != sha256:
            raise SystemExit(f"{name}: the file is not the expected one ({found}). Nothing was saved.")
        if name.startswith("read"):
            known = letters(fetch(repository, version, "inference.yml").decode())
            path.with_suffix(".txt").write_text("\n".join(known), encoding="utf-8", newline="\n")
            print(f"{name}: {len(known)} letters")
        path.write_bytes(data)
        print(f"{name}: {len(data) / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
