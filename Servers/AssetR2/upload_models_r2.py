#!/usr/bin/env python3
"""Publish the five showcase character folders to a Cloudflare R2 bucket."""

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
from datetime import datetime, timezone
import hashlib
import hmac
import http.client
import json
import os
from pathlib import Path
import re
import ssl
import sys
import tempfile
from urllib.parse import urlsplit


HERE = Path(__file__).resolve().parent
SERVERS = HERE.parent
CHARACTERS = SERVERS.parent / "Assets/Content/Art/Characters"
MODELS = ("Aegis_Rover", "Aegis_Lily", "Aegis_LilyMain", "GFL2_Mishty", "GFL2_Suomi")
SETTINGS = {"R2_ENDPOINT", "R2_BUCKET", "R2_PUBLIC_URL", "R2_ACCESS_KEY_ID", "R2_SECRET_ACCESS_KEY"}
SKIP_DIRS = {"editor", "library", "temp", "cache", "obj", "__pycache__", ".git"}
MAX_RELEASE_BYTES = 10_000_000_000
MAX_OBJECT_BYTES = 5 * 1024**3 - 5 * 1024**2
BLOCK_SIZE = 1024 * 1024
EMPTY_SHA = hashlib.sha256(b"").hexdigest()


def load_settings(read_credentials):
    names = SETTINGS if read_credentials else {"R2_PUBLIC_URL"}
    values = {}
    dotenv = HERE / ".env"
    if dotenv.is_file():
        for line in dotenv.read_text(encoding="utf-8-sig").splitlines():
            key, sep, value = line.strip().removeprefix("export ").partition("=")
            key = key.strip()
            if sep and key in names:
                value = value.strip()
                if len(value) >= 2 and value[0] in "\"'" and value[-1] == value[0]:
                    value = value[1:-1]
                values[key] = value
    values.update({key: os.environ[key] for key in names if key in os.environ})
    return values


def hash_stream(stream, copy_to=None):
    digest = hashlib.sha256()
    size = 0
    for chunk in iter(lambda: stream.read(BLOCK_SIZE), b""):
        digest.update(chunk)
        size += len(chunk)
        if copy_to is not None:
            copy_to.write(chunk)
    return digest.hexdigest(), size


def is_link(path):
    return path.is_symlink() or getattr(path, "is_junction", lambda: False)()


def valid_path(path):
    if len(path) > 240 or re.search(r'[\\:<>"|?*\x00-\x1f\x7f-\x9f]', path):
        return False
    return all(not part.endswith((".", " ")) and not re.fullmatch(
        r"(?:AUX|PRN|NUL|CON|COM\d|LPT\d)", part.split(".")[0], re.IGNORECASE
    ) for part in path.split("/"))


def collect_models(public_url):
    entries, blobs, seen = [], {}, set()
    for model in MODELS:
        folder = CHARACTERS / model
        if not folder.is_dir() or is_link(folder):
            raise ValueError(f"Missing model directory: {model}")
        previous_count = len(entries)
        size = 0
        for root, dirs, files in os.walk(folder, onerror=raise_walk_error):
            root = Path(root)
            dirs[:] = sorted(name for name in dirs if name.lower() not in SKIP_DIRS
                             and not name.startswith(".") and not is_link(root / name))
            for name in sorted(files):
                path = root / name
                if (name.startswith(".") or path.suffix.lower() in {".meta", ".tmp", ".cache", ".pyc"}
                        or is_link(path) or not path.is_file()):
                    continue
                relative = path.relative_to(CHARACTERS).as_posix()
                if not valid_path(relative) or relative.casefold() in seen:
                    raise ValueError(f"Invalid or duplicate manifest path: {relative}")
                seen.add(relative.casefold())
                with path.open("rb") as stream:
                    digest, length = hash_stream(stream)
                if length > MAX_OBJECT_BYTES:
                    raise ValueError(f"File exceeds R2 single PUT limit: {relative}")
                size += length
                entries.append({"path": relative, "sha256": digest, "size": length,
                                "url": f"{public_url}/v1/blobs/{digest}"})
                blobs.setdefault(digest, (path, length))
        count = len(entries) - previous_count
        if not count:
            raise ValueError(f"No model assets found in {model}")
        print(f"{model}: {count} files, {size:,} bytes")
    return sorted(entries, key=lambda entry: entry["path"]), blobs


def raise_walk_error(error):
    raise error


def encode_json(value):
    return (json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


class R2:
    def __init__(self, settings):
        endpoint = urlsplit(settings["R2_ENDPOINT"])
        if (endpoint.scheme != "https" or not re.fullmatch(
                r"[a-z0-9.-]+\.r2\.cloudflarestorage\.com", endpoint.netloc)
                or endpoint.path not in ("", "/") or endpoint.query or endpoint.fragment):
            raise ValueError("R2_ENDPOINT must be a Cloudflare R2 HTTPS S3 endpoint")
        self.host = endpoint.netloc
        self.bucket = settings["R2_BUCKET"]
        if not re.fullmatch(r"[a-z0-9][a-z0-9-]{1,61}[a-z0-9]", self.bucket):
            raise ValueError("Invalid R2_BUCKET")
        self.access = settings["R2_ACCESS_KEY_ID"]
        self.secret = settings["R2_SECRET_ACCESS_KEY"]
        if not re.fullmatch(r"[A-Za-z0-9]+", self.access):
            raise ValueError("Invalid R2_ACCESS_KEY_ID")
        self.ssl_context = self._build_ssl_context()

    @staticmethod
    def _build_ssl_context():
        if ssl.get_default_verify_paths().cafile:
            return ssl.create_default_context()
        for candidate in (
            os.environ.get("SSL_CERT_FILE"),
            r"C:\Program Files\Git\mingw64\etc\ssl\certs\ca-bundle.crt",
            r"C:\Program Files\Git\usr\ssl\certs\ca-bundle.crt",
            r"C:\msys64\usr\ssl\certs\ca-bundle.crt",
        ):
            if candidate and Path(candidate).is_file():
                return ssl.create_default_context(cafile=candidate)
        return ssl.create_default_context()

    def request(self, method, key, digest=EMPTY_SHA, body=None, headers=None):
        # The bucket and object keys are fixed ASCII path segments. No URI escaping is needed.
        uri = f"/{self.bucket}/{key}"
        now = datetime.now(timezone.utc)
        date, timestamp = now.strftime("%Y%m%d"), now.strftime("%Y%m%dT%H%M%SZ")
        signed = {"host": self.host, "x-amz-content-sha256": digest, "x-amz-date": timestamp}
        signed.update(headers or {})
        header_names = ";".join(sorted(signed))
        canonical_headers = "".join(f"{name}:{signed[name]}\n" for name in sorted(signed))
        canonical = "\n".join((method, uri, "", canonical_headers, header_names, digest))
        scope = f"{date}/auto/s3/aws4_request"
        to_sign = "\n".join(("AWS4-HMAC-SHA256", timestamp, scope, hashlib.sha256(canonical.encode()).hexdigest()))
        signing_key = ("AWS4" + self.secret).encode()
        for part in (date, "auto", "s3", "aws4_request"):
            signing_key = hmac.digest(signing_key, part.encode(), "sha256")
        signature = hmac.digest(signing_key, to_sign.encode(), "sha256").hex()
        signed["Authorization"] = (f"AWS4-HMAC-SHA256 Credential={self.access}/{scope}, "
                                   f"SignedHeaders={header_names}, Signature={signature}")
        connection = http.client.HTTPSConnection(self.host, timeout=120, context=self.ssl_context)
        try:
            connection.request(method, uri, body, signed)
            response = connection.getresponse()
            status = response.status
            if 200 <= status < 300 or (method == "HEAD" and status == 404):
                return status, response.getheader("Content-Length"), response.getheader("x-amz-meta-sha256")
            raise ValueError(f"R2 {method} {key} failed (HTTP {status})")
        finally:
            connection.close()

    def upload_blob(self, digest, path, size):
        key = f"v1/blobs/{digest}"
        status, remote_size, remote_digest = self.request("HEAD", key)
        if status == 200 and remote_size == str(size) and remote_digest == digest:
            return False
        with tempfile.TemporaryFile() as snapshot, path.open("rb") as stream:
            if hash_stream(stream, snapshot) != (digest, size):
                raise ValueError(f"File changed after inventory: {path.name}")
            snapshot.seek(0)
            self.request("PUT", key, digest, snapshot, {
                "content-length": str(size), "content-type": "application/octet-stream",
                "cache-control": "public,max-age=31536000,immutable", "x-amz-meta-sha256": digest,
            })
        return True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dry-run", action="store_true", help="Preview sizes and manifest without uploading")
    parser.add_argument("--manifest", type=Path, default=SERVERS / "deploy/output/models-manifest.json")
    args = parser.parse_args()

    settings = load_settings(read_credentials=not args.dry_run)
    if not args.dry_run:
        missing = sorted(key for key in SETTINGS if not settings.get(key))
        if missing:
            raise ValueError("Missing R2 settings: " + ", ".join(missing))
    public_url = (settings.get("R2_PUBLIC_URL") or "https://assets.example.com").rstrip("/")
    public = urlsplit(public_url)
    if (public.scheme != "https" or not public.hostname or public.username or public.password
            or public.path or public.query or public.fragment):
        raise ValueError("R2_PUBLIC_URL must be the public HTTPS origin for the bucket")
    entries, blobs = collect_models(public_url)
    version = "models-" + hashlib.sha256(encode_json(entries)).hexdigest()[:24]
    manifest = encode_json({"schema": 1, "version": version, "files": entries})
    if len(entries) > 10_000 or len(manifest) > 4 * 1024**2:
        raise ValueError("Manifest exceeds the HotUpdate client limits")
    logical_size = sum(entry["size"] for entry in entries)
    total = sum(size for _, size in blobs.values()) + 2 * len(manifest)
    print(f"5 models: {len(entries)} files, {logical_size:,} bytes")
    print(f"Release: {len(blobs)} unique blobs + 2 manifests, {total:,} / {MAX_RELEASE_BYTES:,} bytes")
    if max(logical_size, total) >= MAX_RELEASE_BYTES:
        raise ValueError("Model release must be smaller than 10 GB")

    pin = hashlib.sha256(manifest).hexdigest()
    if args.dry_run:
        print(manifest.decode("utf-8"), end="")
        print(f"Dry run: updateManifestSha256={pin}")
        return

    r2 = R2(settings)
    uploaded = 0
    done = 0
    total_blobs = len(blobs)
    with ThreadPoolExecutor(max_workers=8) as pool:
        futures = [pool.submit(r2.upload_blob, digest, path, size) for digest, (path, size) in blobs.items()]
        for fut in as_completed(futures):
            if fut.result():
                uploaded += 1
            done += 1
            if done % 25 == 0 or done == total_blobs:
                print(f"Progress: {done}/{total_blobs} blobs checked ({uploaded} uploaded)", flush=True)
    args.manifest.parent.mkdir(parents=True, exist_ok=True)
    staging = args.manifest.with_name(args.manifest.name + f".{os.getpid()}.tmp")
    try:
        staging.write_bytes(manifest)
        # Publish the client's manifest only after every content-addressed object is available.
        for key in ("models-manifest.json", "v1/manifest"):
            r2.request("PUT", key, pin, manifest, {
                "cache-control": "no-cache", "content-length": str(len(manifest)),
                "content-type": "application/json; charset=utf-8",
            })
        staging.replace(args.manifest)
    finally:
        staging.unlink(missing_ok=True)
    print(f"Uploaded {uploaded} blobs, reused {len(blobs) - uploaded}; manifest: {args.manifest}")
    print(f"updateManifestSha256={pin}")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, http.client.HTTPException) as error:
        sys.exit(str(error))
