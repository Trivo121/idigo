"""Makes the picture search files that the app downloads, from the original SigLIP 2 weights.

    pip install -r requirements.txt
    python make_models.py --out models

Downloads about 1.5 GB the first time. Writes:

    picture.onnx           turns a picture into 768 numbers
    picture-older.onnx     the same, for processors without VNNI
    words.onnx             turns a search into 768 numbers
    tokenizer.json         the word list that belongs to words.onnx
    golden.json            examples with known answers, for testing the C# version
    checksums.json         size and SHA-256 of each file

docs/RESEARCH.md explains why each step is done this way, and what it costs in accuracy.
"""

import argparse
import hashlib
import json
import re
from pathlib import Path

import numpy as np
import onnx
import onnxruntime as ort
import open_clip
import torch
from onnx import numpy_helper
from onnxruntime.quantization import QuantType, quantize_dynamic
from onnxruntime.quantization.matmul_nbits_quantizer import MatMulNBitsQuantizer

SOURCE = "hf-hub:timm/ViT-B-32-SigLIP2-256"
SIZE, WORDS = 256, 64

# Compressing these layers of the picture part ruins it: search falls from 98% to 63%.
# The first is enough on processors with VNNI. The others matter where 8-bit sums can overflow.
FRAGILE = [5]
FRAGILE_OLDER = [5, 0, 6, 9]

PHRASES = [
    "dog on the beach", "exam timetable", "a photo of a red car", "whiteboard with equations", "birthday cake",
    "Pizza receipt, March!", "screenshot of a chat", "mountains at sunset", "passport photo", "x", "2024", "it's a cat",
    "error message on a blue screen", "handwritten notes about thermodynamics", "group of friends at a restaurant",
    " ".join(["long"] * 100),
]


class Picture(torch.nn.Module):
    def __init__(self, model):
        super().__init__()
        self.model = model

    def forward(self, x):
        return self.model.encode_image(x, normalize=True)


class Words(torch.nn.Module):
    def __init__(self, model):
        super().__init__()
        self.model = model

    def forward(self, x):
        return self.model.encode_text(x, normalize=True)


def export(module, example, path):
    with torch.no_grad():
        torch.onnx.export(module, (example,), path, opset_version=17, dynamo=False, input_names=["input"], output_names=["numbers"])


def run(path, inputs):
    options = ort.SessionOptions()
    options.log_severity_level = 3
    session = ort.InferenceSession(path, options, providers=["CPUExecutionProvider"])
    return np.concatenate([session.run(None, {"input": x[None]})[0] for x in inputs])


def compress_picture(original, path, fragile, older):
    skip = [f"/visual/trunk/blocks/blocks.{n}/mlp/fc2/MatMul" for n in fragile]
    # The compression tool ignores names it does not know, which would quietly ruin the result.
    missing = set(skip) - {n.name for n in onnx.load(original, load_external_data=False).graph.node}
    assert not missing, f"layers not found: {missing}"
    quantize_dynamic(
        original, path, weight_type=QuantType.QInt8, per_channel=True, reduce_range=older, op_types_to_quantize=["MatMul", "Gemm"],
        nodes_to_exclude=skip,
    )


def trim_word_list(tokenizer_file, out):
    """Keeps lower-case English pieces. Searches are lower-cased first, so nothing else is reachable."""
    data = json.loads(Path(tokenizer_file).read_text(encoding="utf-8"))
    pieces = data["model"]["vocab"]
    special = {t["content"] for t in data["added_tokens"] if t["id"] < 4}
    kept = [
        p for p in sorted(pieces, key=pieces.get)
        if p in special or re.fullmatch(r"<0x[0-9A-F]{2}>", p) or (re.fullmatch(r"[\x20-\x7e▁\n\t]*", p) and p == p.lower())
    ]
    old_ids = np.array([pieces[p] for p in kept])
    vocab = {p: i for i, p in enumerate(kept)}
    merges = [m if isinstance(m, list) else m.split(" ") for m in data["model"]["merges"]]
    data["model"]["merges"] = [m for m in merges if m[0] in vocab and m[1] in vocab and "".join(m) in vocab]
    data["model"]["vocab"] = vocab
    data["added_tokens"] = [{**t, "id": vocab[t["content"]]} for t in data["added_tokens"] if t["content"] in vocab]
    for t in data["post_processor"]["special_tokens"].values():
        t["ids"] = [vocab[x] for x in t["tokens"]]
    Path(out).write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
    return old_ids


def compress_words(original, path, old_ids):
    half = path.with_suffix(".half.onnx")
    quantize_dynamic(original, half, weight_type=QuantType.QInt8, op_types_to_quantize=["Gather"])
    quantizer = MatMulNBitsQuantizer(onnx.load(half), bits=4, block_size=32, is_symmetric=True, accuracy_level=4)
    quantizer.process()
    model = quantizer.model.model
    tables = [t for t in model.graph.initializer if len(t.dims) == 2 and t.dims[0] > len(old_ids)]
    assert len(tables) == 1, "expected exactly one word table"
    tables[0].CopyFrom(numpy_helper.from_array(numpy_helper.to_array(tables[0])[old_ids].copy(), tables[0].name))
    onnx.save(model, path)
    half.unlink()


def test_picture():
    """A picture that any language can compute exactly: 256 x 256, with red, green and blue at (x, y)."""
    y, x = np.mgrid[0:256, 0:256]
    levels = np.stack([(x * x // 64 + y) % 256, (x + y * y // 64) % 256, (x * y // 128) % 256])
    return (levels.astype(np.float32) / 127.5 - 1)[None]


def main():
    args = argparse.ArgumentParser()
    args.add_argument("--source", default=SOURCE)
    args.add_argument("--out", type=Path, default=Path("models"))
    args = args.parse_args()
    out = args.out
    out.mkdir(parents=True, exist_ok=True)

    model = open_clip.create_model(args.source).eval()
    tokenizer = open_clip.get_tokenizer(args.source)
    tokens = tokenizer(PHRASES).numpy()
    generator = np.random.default_rng(0)
    # Smooth random pictures. Enough to notice a broken file, not to judge search quality.
    pictures = torch.nn.functional.interpolate(torch.tensor(generator.uniform(-1, 1, (8, 3, 8, 8)), dtype=torch.float32), SIZE, mode="bicubic").clamp(-1, 1).numpy()

    big_picture, big_words = out / "picture.full.onnx", out / "words.full.onnx"
    export(Picture(model), torch.zeros(1, 3, SIZE, SIZE), big_picture)
    export(Words(model), torch.ones(1, WORDS, dtype=torch.long), big_words)
    del model

    compress_picture(big_picture, out / "picture.onnx", FRAGILE, older=False)
    compress_picture(big_picture, out / "picture-older.onnx", FRAGILE_OLDER, older=True)

    tokenizer.tokenizer.save_pretrained(out / "full-tokenizer")
    old_ids = trim_word_list(out / "full-tokenizer" / "tokenizer.json", out / "tokenizer.json")
    compress_words(big_words, out / "words.onnx", old_ids)

    new_ids = np.full(int(max(old_ids.max(), tokens.max())) + 1, -1)
    new_ids[old_ids] = np.arange(len(old_ids))
    trimmed = new_ids[tokens]
    assert (trimmed >= 0).all(), "an English phrase needs a piece that was cut"

    # The trimmed word list must cut words up exactly as the full one does.
    from tokenizers import Tokenizer

    small = Tokenizer.from_file(str(out / "tokenizer.json"))
    for phrase, expected in zip(PHRASES, trimmed):
        ids = small.encode(tokenizer.clean_fn(phrase)).ids[:WORDS]
        assert ids == expected[: len(ids)].tolist() and not expected[len(ids):].any(), phrase

    def closeness(a, b):
        return float((a * b).sum(1).min() / np.linalg.norm(a, axis=1).max() / np.linalg.norm(b, axis=1).max())

    word_numbers = run(out / "words.onnx", trimmed)
    original = run(big_picture, pictures)
    for name in ("picture.onnx", "picture-older.onnx"):
        print(f"{name}, lowest similarity to the original:", round(closeness(original, run(out / name, pictures)), 4))
    print("words.onnx, lowest similarity to the original:", round(closeness(run(big_words, tokens), word_numbers), 4))

    golden = {
        "note": "phrase: what the user types. ids: after cleaning and cutting into pieces, filled up with 0 to 64. numbers: the first 16 of 768. pictures: all 768 numbers for test_picture() in make_models.py.",
        "pictures": {f: run(out / f, test_picture())[0].round(6).tolist() for f in ("picture.onnx", "picture-older.onnx")},
        "words": [{"phrase": p, "cleaned": tokenizer.clean_fn(p), "ids": i.tolist(), "numbers": n[:16].round(5).tolist()} for p, i, n in zip(PHRASES, trimmed, word_numbers)],
    }
    (out / "golden.json").write_text(json.dumps(golden, indent=1, ensure_ascii=False), encoding="utf-8")

    big_picture.unlink()
    big_words.unlink()
    files = ["picture.onnx", "picture-older.onnx", "words.onnx", "tokenizer.json"]
    sums = {f: {"bytes": (out / f).stat().st_size, "sha256": hashlib.sha256((out / f).read_bytes()).hexdigest()} for f in files}
    (out / "checksums.json").write_text(json.dumps(sums, indent=1), encoding="utf-8")
    for name, s in sums.items():
        print(f"{name:20} {s['bytes'] / 1e6:6.1f} MB")


if __name__ == "__main__":
    main()
