import argparse
import hashlib
import json
import os
import posixpath
import shutil
import tempfile
import zipfile
from datetime import datetime, timezone

PROJ = r"E:\Antigravity\weasel-rime-ice"
RIME_ICE_ZIP = os.path.join(PROJ, "downloads", "rime-ice-main.zip")
RIME_ICE_OUT = os.path.join(PROJ, "payload", "rime-ice")

EXPECTED_ROOT = "rime-ice-main"
IGNORED_EXACT = {".gitignore", "LICENSE", "README.md", "custom_phrase.txt"}
IGNORED_PREFIXES = (".github/", ".git/", "others/")

DEFAULT_COMMIT_SHA = "a324536f15d6"
DEFAULT_COMMIT_DATE = "2026-12-14T05:27:59Z"
DEFAULT_COMMIT_MSG = "dict(cn): 补充滑蛋、卤料等 11 个词并修正「硌硬」误报 (#1660)"


def git_blob_sha1(data: bytes) -> str:
    h = hashlib.sha1()
    h.update(f"blob {len(data)}\0".encode("ascii"))
    h.update(data)
    return h.hexdigest()


def file_sha256(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def safe_rel_path(zip_entry: str) -> str | None:
    if "\\" in zip_entry or zip_entry.startswith("/") or ":" in zip_entry:
        raise ValueError(f"Unsafe ZIP entry path: {zip_entry}")
    parts = zip_entry.split("/", 1)
    if len(parts) < 2 or parts[0] != EXPECTED_ROOT:
        raise ValueError(f"Unexpected ZIP root folder in entry: {zip_entry}")
    rel = parts[1]
    if not rel:
        return None
    norm = posixpath.normpath(rel)
    if norm in (".", "..") or norm.startswith("../") or norm.startswith("/"):
        raise ValueError(f"Path traversal detected in ZIP entry: {zip_entry}")
    return norm


def prepare_rime_ice(zip_path: str, commit_sha: str, commit_date: str, commit_msg: str):
    if not os.path.isfile(zip_path):
        raise FileNotFoundError(f"ZIP archive not found: {zip_path}")

    zip_digest = file_sha256(zip_path)
    staging_dir = tempfile.mkdtemp(prefix="rime_ice_stage_", dir=os.path.dirname(RIME_ICE_OUT))
    staging_real = os.path.realpath(staging_dir)

    try:
        manifest_files = {}
        with zipfile.ZipFile(zip_path, "r") as zf:
            bad = zf.testzip()
            if bad is not None:
                raise zipfile.BadZipFile(f"Corrupt ZIP entry: {bad}")

            for info in zf.infolist():
                if info.is_dir():
                    continue
                rel = safe_rel_path(info.filename)
                if not rel:
                    continue
                if rel in IGNORED_EXACT or any(rel.startswith(p) for p in IGNORED_PREFIXES):
                    continue

                dst = os.path.realpath(os.path.join(staging_real, rel.replace("/", os.sep)))
                if not dst.startswith(staging_real + os.sep):
                    raise ValueError(f"Resolved output escapes staging dir: {dst}")

                data = zf.read(info.filename)
                os.makedirs(os.path.dirname(dst), exist_ok=True)
                with open(dst, "wb") as f:
                    f.write(data)
                manifest_files[rel] = git_blob_sha1(data)

        if not manifest_files:
            raise RuntimeError("No rime-ice files extracted from ZIP.")

        manifest = {
            "weasel_version": "0.18.0",
            "commit_sha": commit_sha,
            "commit_date": commit_date,
            "commit_message": commit_msg,
            "zip_sha256": zip_digest,
            "updated_at": datetime.now(timezone.utc).strftime("%Y-%m-%d %H:%M:%S"),
            "files": manifest_files,
        }
        with open(os.path.join(staging_real, "rime-ice-manifest.json"), "w", encoding="utf-8") as f:
            json.dump(manifest, f, ensure_ascii=False, indent=2)

        # 全部校验与解压成功后再替换正式输出目录
        if os.path.exists(RIME_ICE_OUT):
            shutil.rmtree(RIME_ICE_OUT)
        os.rename(staging_real, RIME_ICE_OUT)
        print(f"Prepared {len(manifest_files)} rime-ice files + verified manifest (zip_sha256={zip_digest[:12]}).")
    except Exception:
        if os.path.exists(staging_real):
            shutil.rmtree(staging_real, ignore_errors=True)
        raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Safely unpack rime-ice ZIP and generate SHA1 manifest.")
    parser.add_argument("--zip", default=RIME_ICE_ZIP)
    parser.add_argument("--commit-sha", default=DEFAULT_COMMIT_SHA)
    parser.add_argument("--commit-date", default=DEFAULT_COMMIT_DATE)
    parser.add_argument("--commit-msg", default=DEFAULT_COMMIT_MSG)
    args = parser.parse_args()
    prepare_rime_ice(args.zip, args.commit_sha, args.commit_date, args.commit_msg)
